// Past forecasts against the real weather, on the front page (Views/Home/Index.cshtml).
// Loads PastForecastData from the address in #past-charts data-url. Coloured lines are the forecasts,
// black lines the "real" values: what each source gave as its current conditions at the time, which is
// weather model output, not station measurements. The buttons in #past-controls choose the measure, the
// period, and one chart per forecast day, one below another, or all days on one chart.

import {
    byId, DASH_STYLES, format, lineKey, renderChart, renderLegend, renderOnResize, renderTable, timeFormats, valueRange, valuesByTime,
    type ChartLine, type ChartOptions, type TimeFormats,
} from './line-chart.js';

// ---------- data from the server (Models/PastForecastData.cs, serialized as camelCase) ----------

/** t: target time (Unix ms); c: temperature, °C; w: wind speed, m/s; r: relative humidity, %; h: hours the values stand for. */
interface PastPoint {
    t: number;
    c: number;
    w: number;
    r: number | null;
    h: number;
}

interface PastSeries {
    title: string;
    colorSlot: number;
    points: PastPoint[];
}

interface PastForecastData {
    timeZone: string;
    /** Time range of every chart (Unix ms). */
    from: number;
    to: number;
    actual: PastSeries[];
    /** day 1: the date the forecast was made; day 2: the next date; ... */
    days: { day: number; series: PastSeries[] }[];
}

// ---------- measures ----------

type MetricKey = 'temperature' | 'wind' | 'humidity';

interface Metric extends Pick<ChartOptions, 'unit' | 'digits' | 'fromZero' | 'max'> {
    label: string;
    value: (p: PastPoint) => number | null;
}

// No precipitation: the current conditions hold 15-minute amounts (Open-Meteo) or the amount for the
// coming hour (MET Norway), which don't compare with the forecasts' totals for the hour before.
const METRICS: Record<MetricKey, Metric> = {
    temperature: { label: 'Temperature', unit: '°C', digits: 1, value: p => p.c },
    wind: { label: 'Wind speed', unit: 'm/s', digits: 1, value: p => p.w, fromZero: true },
    humidity: { label: 'Humidity', unit: '%', digits: 0, value: p => p.r, fromZero: true, max: 100 },
};

// ---------- the charts ----------

const toPoints = (s: PastSeries, metric: Metric): ChartLine['points'] =>
    s.points.map(p => ({ t: p.t, value: metric.value(p), intervalHours: p.h }));

/** "Day 1: same date as the forecast", "Day 3: 2 days ahead" */
function dayTitle(day: number): string {
    const ahead = day === 1 ? 'same date as the forecast' : day === 2 ? '1 day ahead' : `${day - 1} days ahead`;
    return `Day ${day}: ${ahead}`;
}

const forecastLine = (s: PastSeries, metric: Metric): ChartLine =>
    ({ title: s.title, color: `var(--series-${s.colorSlot})`, points: toPoints(s, metric) });

/** All black; the dash pattern tells the sources apart. */
const actualLines = (data: PastForecastData, metric: Metric): ChartLine[] => data.actual.map((s, i) => ({
    title: `Real: ${s.title}`,
    color: 'var(--actual)',
    dash: DASH_STYLES[i % DASH_STYLES.length],
    points: toPoints(s, metric),
}));

function message(text: string): HTMLParagraphElement {
    const p = document.createElement('p');
    p.className = 'muted';
    p.setAttribute('role', 'status');
    p.textContent = text;
    return p;
}

interface PastChart {
    title: string;
    /** In drawing order: the last one is on top. */
    lines: ChartLine[];
    /** Lines named in the legend, and the table's columns; the chart's lines when left out. */
    legendLines?: ChartLine[];
    tableLines?: ChartLine[];
    note?: string;
    tooltipBody?: ChartOptions['tooltipBody'];
}

/** Adds a card with the title, legend, chart and table. */
function addChart(
    container: HTMLElement, { title, lines, legendLines = lines, tableLines = lines, note, tooltipBody }: PastChart,
    metric: Metric, times: TimeFormats, axes: Pick<ChartOptions, 'timeRange' | 'valueRange'>,
): void {
    const card = document.createElement('div');
    card.className = 'viz-card';

    const heading = document.createElement('h3');
    heading.textContent = title;
    const legend = document.createElement('ul');
    legend.className = 'viz-legend';
    legend.setAttribute('aria-label', 'Lines');
    const chart = document.createElement('div');
    chart.className = 'viz-chart';

    const details = document.createElement('details');
    details.className = 'viz-details';
    const summary = document.createElement('summary');
    summary.textContent = 'Show as table';
    const wrap = document.createElement('div');
    wrap.className = 'viz-table-wrap';
    const table = document.createElement('table');
    table.className = 'data-table viz-table';
    wrap.append(table);
    details.append(summary, wrap);
    // Filled when first opened: a month is about 700 rows for every chart.
    details.addEventListener('toggle', () => renderTable(table, tableLines, `${metric.label}, ${title}`, metric, times), { once: true });

    const noteEl = document.createElement('div');
    noteEl.className = 'viz-note';
    noteEl.textContent = note ?? '';
    noteEl.hidden = !note;

    card.append(heading, legend, chart, noteEl, details);
    container.append(card);

    renderLegend(legend, legendLines);
    renderOnResize(chart, () => renderChart(chart, lines, {
        unit: metric.unit, digits: metric.digits, fromZero: metric.fromZero, max: metric.max,
        ...axes, times, tooltipBody,
        ariaLabel: `${metric.label}: past forecasts and real values. ${title}. The same values are in the table below.`,
    }));
}

/** One chart per forecast day. */
function separateCharts(data: PastForecastData, actual: ChartLine[], metric: Metric): PastChart[] {
    return data.days.map(({ day, series }) => ({
        title: dayTitle(day),
        // Real values last, so they are drawn on top.
        lines: [...series.map(s => forecastLine(s, metric)), ...actual],
    }));
}

/** All forecast days on one chart: the colour is the source, and the further ahead, the fainter. */
function combinedChart(data: PastForecastData, actual: ChartLine[], metric: Metric): PastChart {
    const lastDay = Math.max(...data.days.map(d => d.day));
    const forecasts = data.days.flatMap(({ day, series }) => series.map(s => ({
        day,
        source: s.title,
        line: {
            ...forecastLine(s, metric),
            title: `Day ${day}: ${s.title}`,
            opacity: lastDay === 1 ? 1 : 1 - 0.75 * (day - 1) / (lastDay - 1),
        },
    })));

    // One full-strength entry per source, whichever days it has.
    const sources = new Map(data.days.flatMap(d => d.series).map(s => [s.title, forecastLine({ ...s, points: [] }, metric)] as const));
    for (const s of data.actual) if (!sources.has(s.title)) sources.set(s.title, forecastLine({ ...s, points: [] }, metric));
    const forecastSources = new Set(forecasts.map(f => f.source));

    return {
        title: 'All forecast days',
        lines: [...forecasts.map(f => f.line).reverse(), ...actual],
        legendLines: [...[...sources.values()].filter(l => forecastSources.has(l.title)), ...actual],
        tableLines: [...forecasts.map(f => f.line), ...actual],
        note: lastDay === 1 ? undefined : 'The fainter a coloured line, the further ahead the forecast was made: day 1 is the strongest.',
        tooltipBody: dayGrid(
            [...sources.values()],
            [
                { label: 'Real', lines: new Map(data.actual.map((s, i) => [s.title, actual[i]] as const)), withKey: true },
                ...data.days.map(({ day }) => ({
                    label: `Day ${day}`,
                    lines: new Map(forecasts.filter(f => f.day === day).map(f => [f.source, f.line] as const)),
                })),
            ],
            metric),
    };
}

/** Tooltip content for many lines: a small table with a column per source and a row per forecast day. */
function dayGrid(
    columns: ChartLine[], rows: { label: string; lines: Map<string, ChartLine>; withKey?: boolean }[], metric: Metric,
): (t: number) => Node {
    const cells = rows.map(({ label, lines, withKey }) => ({
        label,
        cells: columns.map(c => {
            const line = lines.get(c.title);
            return { key: withKey ? line : undefined, values: line && valuesByTime(line) };
        }),
    }));

    return t => {
        const table = document.createElement('table');
        table.className = 'viz-tooltip-grid';
        const head = table.createTHead().insertRow();
        head.insertCell();
        for (const column of columns) {
            const th = document.createElement('th');
            th.scope = 'col';
            th.append(lineKey(column), column.title);
            head.append(th);
        }
        const body = table.createTBody();
        for (const row of cells) {
            const tr = body.insertRow();
            const th = document.createElement('th');
            th.scope = 'row';
            th.textContent = row.label;
            tr.append(th);
            for (const { key, values } of row.cells) {
                const td = tr.insertCell();
                if (key) td.append(lineKey(key));
                td.append(format(values?.get(t), metric));
            }
        }
        return table;
    };
}

/** Loads the last months of data; "0" for everything. */
async function load(url: string, months: string): Promise<PastForecastData> {
    const address = new URL(url, location.href);
    address.searchParams.set('months', months);
    const response = await fetch(address);
    if (!response.ok) throw new Error(`Past forecasts: HTTP ${response.status}`);
    return await response.json() as PastForecastData;
}

function init(container: HTMLElement): void {
    const controlsEl = byId<HTMLDivElement>('past-controls');
    const chosen = (name: string): string | undefined =>
        controlsEl.querySelector<HTMLInputElement>(`input[name="${name}"]:checked`)?.value;

    /** Data by period, so going back to one doesn't load it again. */
    const loaded = new Map<string, PastForecastData>();

    function render(data: PastForecastData): void {
        if (!data.days.length) {
            container.replaceChildren(message('No past forecasts in this period yet. Forecasts are collected every day at 09:00 UTC.'));
            return;
        }

        const metric = METRICS[(chosen('past-metric') ?? 'temperature') as MetricKey];
        const actual = actualLines(data, metric);
        const separate = separateCharts(data, actual, metric);
        // The same axes for every chart, so they can be compared by eye.
        const axes = {
            timeRange: [data.from, data.to] as [number, number],
            valueRange: valueRange(separate.flatMap(c => c.lines)) ?? undefined,
        };
        const times = timeFormats(data.timeZone);
        const charts = chosen('past-view') === 'one' ? [combinedChart(data, actual, metric)] : separate;
        container.replaceChildren();
        for (const chart of charts) addChart(container, chart, metric, times, axes);
    }

    /** Shows what the buttons say, loading the period's data first when needed. */
    async function update(): Promise<void> {
        const months = chosen('past-months') ?? '1';
        try {
            let data = loaded.get(months);
            if (!data) {
                container.setAttribute('aria-busy', 'true');
                data = await load(container.dataset.url ?? '', months);
                loaded.set(months, data);
            }
            // Another period was chosen while this one was loading: that choice draws its own.
            if (months !== (chosen('past-months') ?? '1')) return;
            render(data);
        } catch (error) {
            console.error(error);
            if (months !== (chosen('past-months') ?? '1')) return;
            container.replaceChildren(message('The past forecasts could not be loaded. Reload the page to try again.'));
        }
        container.removeAttribute('aria-busy');
        controlsEl.hidden = false;
    }

    controlsEl.addEventListener('change', () => void update());
    void update();
}

const container = document.getElementById('past-charts');
if (container) init(container);
