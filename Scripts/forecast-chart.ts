// Hourly forecast chart for the front page (Views/Home/Index.cshtml).
// Reads the JSON in #forecast-data (ForecastChartData) and draws one line per source,
// labelled with the source's Title. One measure at a time: a single y-axis.

// ---------- data from the server (Models/HomeViewModel.cs, serialized as camelCase) ----------

/** One forecast step. t: target time (Unix ms). Precipitation is the total over the intervalHours ending at t. */
interface ForecastPoint {
    t: number;
    temperature: number;
    humidity: number | null;
    wind: number;
    precipitation: number;
    intervalHours: number;
}

interface ForecastSeries {
    title: string;
    /** Fixed colour slot (1-8) for this source. */
    colorSlot: number;
    /** When this forecast was fetched (Unix ms). */
    fetchedAt: number;
    points: ForecastPoint[];
}

interface ForecastChartData {
    /** IANA time zone of the location, used to label the time axis. */
    timeZone: string;
    series: ForecastSeries[];
}

// ---------- chart types ----------

type MetricKey = 'temperature' | 'precipitation' | 'wind' | 'humidity';

interface Metric {
    label: string;
    unit: string;
    digits: number;
    value: (p: ForecastPoint) => number | null;
    /** Start the y-axis at 0. */
    fromZero?: boolean;
    /** Fixed top of the y-axis. */
    max?: number;
    /** Extra explanation under the chart. */
    note?: string;
}

interface ChartSeries extends ForecastSeries {
    color: string;
    byTime: Map<number, ForecastPoint>;
}

interface Scale {
    lo: number;
    hi: number;
    ticks: number[];
    step: number;
}

const METRICS: Record<MetricKey, Metric> = {
    temperature: { label: 'Temperature', unit: '°C', digits: 1, value: p => p.temperature },
    // Per hour, so hourly totals and 6-hour totals (MET Norway beyond ~2.5 days) compare fairly.
    precipitation: {
        label: 'Precipitation', unit: 'mm/h', digits: 2, fromZero: true,
        value: p => p.precipitation / Math.max(1, p.intervalHours),
        note: 'Precipitation is per hour, for the period ending at each time; where a source gives 6-hour totals, their hourly average is shown.',
    },
    wind: { label: 'Wind speed', unit: 'm/s', digits: 1, value: p => p.wind, fromZero: true },
    humidity: { label: 'Humidity', unit: '%', digits: 0, value: p => p.humidity, fromZero: true, max: 100 },
};

const SVG_NS = 'http://www.w3.org/2000/svg';

// ---------- small helpers ----------

function byId<T extends HTMLElement>(id: string): T {
    const element = document.getElementById(id);
    if (!element) throw new Error(`#${id} is missing from the page.`);
    return element as T;
}

function svg<K extends keyof SVGElementTagNameMap>(
    name: K,
    attrs: Record<string, string | number> = {},
    style: Partial<CSSStyleDeclaration> = {},
): SVGElementTagNameMap[K] {
    const node = document.createElementNS(SVG_NS, name);
    for (const [k, v] of Object.entries(attrs)) node.setAttribute(k, String(v));
    Object.assign(node.style, style);
    return node;
}

/** Line key: a short stroke of the series colour; text stays in the text inks. */
function lineKey(color: string): HTMLSpanElement {
    const key = document.createElement('span');
    key.className = 'viz-key';
    key.style.setProperty('--key', color);
    return key;
}

const format = (value: number | null, metric: Metric): string =>
    value == null ? '—' : `${value.toFixed(metric.digits)} ${metric.unit}`;

function niceScale(min: number, max: number, metric: Metric): Scale {
    if (metric.fromZero) min = Math.min(0, min);
    if (metric.max != null) max = metric.max;
    if (min === max) max = min + 1;
    const rough = (max - min) / 5;
    const magnitude = 10 ** Math.floor(Math.log10(rough));
    const norm = rough / magnitude;
    const step = (norm < 1.5 ? 1 : norm < 3 ? 2 : norm < 7 ? 5 : 10) * magnitude;
    const lo = Math.floor(min / step) * step;
    const hi = Math.ceil(max / step) * step;
    const ticks: number[] = [];
    for (let v = lo; v <= hi + step / 2; v += step) ticks.push(Number(v.toFixed(10)));
    return { lo, hi, ticks, step };
}

// ---------- the chart ----------

function init(dataEl: HTMLElement): void {
    const data = JSON.parse(dataEl.textContent ?? '{}') as ForecastChartData;
    const chartEl = byId<HTMLDivElement>('forecast-chart');
    const legendEl = byId<HTMLUListElement>('forecast-legend');
    const tableEl = byId<HTMLTableElement>('forecast-table');
    const noteEl = byId<HTMLDivElement>('forecast-note');

    // Times are shown in the location's time zone, not the viewer's.
    let timeZone = data.timeZone || 'UTC';
    try { new Intl.DateTimeFormat(undefined, { timeZone }); } catch { timeZone = 'UTC'; }
    // en-GB, 24-hour: "Sun 20", "Sun 20 Dec, 18:00" — the same style as the server-rendered cards.
    const fmtDay = new Intl.DateTimeFormat('en-GB', { timeZone, weekday: 'short', day: 'numeric' });
    const fmtFull = new Intl.DateTimeFormat('en-GB', {
        timeZone, weekday: 'short', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
    });
    const fmtHour = new Intl.DateTimeFormat('en-GB', { timeZone, hour: '2-digit', hourCycle: 'h23' });
    const localHour = (t: number): number => Number(fmtHour.formatToParts(t).find(p => p.type === 'hour')?.value);

    const series: ChartSeries[] = data.series.map(s => ({
        ...s,
        color: `var(--series-${s.colorSlot})`,
        byTime: new Map(s.points.map(p => [p.t, p] as const)),
    }));
    const times = [...new Set(series.flatMap(s => s.points.map(p => p.t)))].sort((a, b) => a - b);

    let metricKey: MetricKey = 'temperature';

    // ---------- legend, note, table ----------

    function renderLegend(): void {
        legendEl.replaceChildren();
        if (series.length < 2) { legendEl.hidden = true; return; }
        legendEl.hidden = false;
        for (const s of series) {
            const li = document.createElement('li');
            const name = document.createElement('span');
            name.textContent = s.title;
            li.append(lineKey(s.color), name);
            legendEl.append(li);
        }
    }

    function renderNote(metric: Metric): void {
        const fetched = series.map(s => `${s.title}: ${fmtFull.format(s.fetchedAt)}`).join(' · ');
        noteEl.textContent = `Latest forecast fetched — ${fetched}.` + (metric.note ? ` ${metric.note}` : '');
    }

    function renderTable(metric: Metric): void {
        tableEl.replaceChildren();
        const caption = tableEl.createCaption();
        caption.textContent = `${metric.label} (${metric.unit}), times in ${timeZone}`;

        const headRow = tableEl.createTHead().insertRow();
        for (const text of ['Time', ...series.map(s => s.title)]) {
            const th = document.createElement('th');
            th.scope = 'col';
            th.textContent = text;
            headRow.append(th);
        }

        const body = tableEl.createTBody();
        for (const t of times) {
            const row = body.insertRow();
            const th = document.createElement('th');
            th.scope = 'row';
            th.textContent = fmtFull.format(t);
            row.append(th);
            for (const s of series) {
                const p = s.byTime.get(t);
                row.insertCell().textContent = p ? format(metric.value(p), metric) : '—';
            }
        }
    }

    // ---------- chart ----------

    function renderChart(metric: Metric): void {
        chartEl.replaceChildren();

        const width = Math.max(chartEl.clientWidth, 320);
        const height = 320;
        const root = svg('svg', {
            viewBox: `0 0 ${width} ${height}`, height, role: 'img',
            'aria-label': `Hourly ${metric.label.toLowerCase()} forecast from ${series.length} source(s). The same values are in the table below.`,
        });
        chartEl.append(root);

        // Room on the right for the direct labels (source titles at the line ends).
        const probe = svg('text');
        root.append(probe);
        let labelWidth = 0;
        for (const s of series) {
            probe.textContent = s.title;
            labelWidth = Math.max(labelWidth, probe.getComputedTextLength());
        }
        probe.remove();

        const m = { top: 28, right: Math.min(labelWidth + 30, width * 0.35), bottom: 28, left: 44 };
        const plotW = width - m.left - m.right;
        const plotH = height - m.top - m.bottom;

        const values = series.flatMap(s => s.points.map(metric.value)).filter((v): v is number => v != null);
        const scale = niceScale(Math.min(...values), Math.max(...values), metric);
        const t0 = times[0];
        const t1 = times[times.length - 1];
        const x = (t: number): number => m.left + (t1 === t0 ? 0 : (t - t0) / (t1 - t0)) * plotW;
        const y = (v: number): number => m.top + (1 - (v - scale.lo) / (scale.hi - scale.lo)) * plotH;

        // Grid and y-axis labels (recessive).
        for (const tick of scale.ticks) {
            const isBase = tick === scale.lo;
            root.append(svg('line', { x1: m.left, x2: m.left + plotW, y1: y(tick), y2: y(tick) },
                { stroke: isBase ? 'var(--axis)' : 'var(--grid)', strokeWidth: '1px' }));
            const label = svg('text', { x: m.left - 8, y: y(tick), 'text-anchor': 'end', 'dominant-baseline': 'middle' },
                { fill: 'var(--text-secondary)' });
            label.textContent = Number.isInteger(scale.step) ? String(tick) : tick.toFixed(1);
            root.append(label);
        }
        // Unit above the axis labels, clear of the top tick.
        const unitLabel = svg('text', { x: m.left - 8, y: m.top - 14, 'text-anchor': 'end' }, { fill: 'var(--text-secondary)' });
        unitLabel.textContent = metric.unit;
        if (scale.ticks.length) root.append(unitLabel);

        // X-axis: one tick per local midnight, thinned so labels don't collide.
        const midnights = times.filter(t => localHour(t) === 0);
        const every = Math.max(1, Math.ceil(64 / (plotW / Math.max(1, (t1 - t0) / 86400000))));
        midnights.forEach((t, i) => {
            if (i % every) return;
            root.append(svg('line', { x1: x(t), x2: x(t), y1: m.top + plotH, y2: m.top + plotH + 4 }, { stroke: 'var(--axis)' }));
            const label = svg('text', { x: x(t), y: m.top + plotH + 18, 'text-anchor': 'middle' }, { fill: 'var(--text-secondary)' });
            label.textContent = fmtDay.format(t);
            root.append(label);
        });

        // Lines: 2px, broken where a value is missing.
        for (const s of series) {
            let d = '';
            let pen = false;
            for (const p of s.points) {
                const v = metric.value(p);
                if (v == null) { pen = false; continue; }
                d += `${pen ? 'L' : 'M'}${x(p.t).toFixed(1)},${y(v).toFixed(1)}`;
                pen = true;
            }
            root.append(svg('path', { d, fill: 'none', 'stroke-linejoin': 'round', 'stroke-linecap': 'round' },
                { stroke: s.color, strokeWidth: '2px' }));
        }

        // Direct labels at the right, at each line's last value, nudged apart so they don't overlap.
        const ends = series.map(s => {
            const last = [...s.points].reverse().map(metric.value).find((v): v is number => v != null);
            return { s, y: last != null ? y(last) : m.top };
        }).sort((a, b) => a.y - b.y);
        for (let i = 1; i < ends.length; i++) ends[i].y = Math.max(ends[i].y, ends[i - 1].y + 16);
        const overflow = ends.length ? ends[ends.length - 1].y - (m.top + plotH) : 0;
        if (overflow > 0) ends.forEach(e => { e.y -= overflow; });
        for (const e of ends) {
            const lx = m.left + plotW + 8;
            root.append(svg('line', { x1: lx, x2: lx + 12, y1: e.y, y2: e.y }, { stroke: e.s.color, strokeWidth: '2px', strokeLinecap: 'round' }));
            const label = svg('text', { x: lx + 18, y: e.y, 'dominant-baseline': 'middle' }, { fill: 'var(--text-primary)' });
            label.textContent = e.s.title;
            root.append(label);
        }

        // Hover / keyboard layer: crosshair snaps to the nearest hour, tooltip lists every source.
        const crosshair = svg('line', { y1: m.top, y2: m.top + plotH, visibility: 'hidden' }, { stroke: 'var(--axis)', strokeWidth: '1px' });
        const dots = svg('g');
        root.append(crosshair, dots);

        const overlay = svg('rect', {
            x: m.left, y: m.top, width: plotW, height: plotH, fill: 'transparent', tabindex: 0,
            class: 'viz-overlay', 'aria-label': 'Forecast chart. Use the left and right arrow keys to read values.',
        });
        root.append(overlay);
        const focusRing = document.createElement('div');
        focusRing.className = 'viz-focus-ring';
        focusRing.hidden = true;
        chartEl.append(focusRing);

        const tooltip = document.createElement('div');
        tooltip.className = 'viz-tooltip';
        tooltip.hidden = true;
        chartEl.append(tooltip);

        let index = -1;

        function show(i: number): void {
            index = Math.max(0, Math.min(times.length - 1, i));
            const t = times[index];
            const cx = x(t);
            crosshair.setAttribute('x1', String(cx));
            crosshair.setAttribute('x2', String(cx));
            crosshair.setAttribute('visibility', 'visible');

            dots.replaceChildren();
            tooltip.replaceChildren();
            const head = document.createElement('div');
            head.className = 'viz-tooltip-time';
            head.textContent = fmtFull.format(t);
            tooltip.append(head);

            for (const s of series) {
                const p = s.byTime.get(t);
                const v = p ? metric.value(p) : null;
                if (v != null) {
                    dots.append(svg('circle', { cx, cy: y(v), r: 4 }, { fill: s.color, stroke: 'var(--surface-1)', strokeWidth: '2px' }));
                }
                const row = document.createElement('div');
                row.className = 'viz-tooltip-row';
                const value = document.createElement('strong');
                value.textContent = format(v, metric);
                const name = document.createElement('span');
                name.textContent = s.title;
                row.append(lineKey(s.color), value, name);
                tooltip.append(row);
            }

            tooltip.hidden = false;
            const tipW = tooltip.offsetWidth;
            tooltip.style.left = `${cx + 12 + tipW > width ? cx - 12 - tipW : cx + 12}px`;
            tooltip.style.top = `${m.top}px`;
        }

        function hide(): void {
            index = -1;
            crosshair.setAttribute('visibility', 'hidden');
            dots.replaceChildren();
            tooltip.hidden = true;
        }

        function nearestIndex(t: number): number {
            let lo = 0;
            let hi = times.length - 1;
            while (hi - lo > 1) {
                const mid = (lo + hi) >> 1;
                if (times[mid] < t) lo = mid; else hi = mid;
            }
            return Math.abs(times[lo] - t) <= Math.abs(times[hi] - t) ? lo : hi;
        }

        const moves: Record<string, number> = { ArrowLeft: -1, ArrowRight: 1, PageUp: -24, PageDown: 24 };

        overlay.addEventListener('pointermove', e => {
            const px = e.clientX - root.getBoundingClientRect().left;
            show(nearestIndex(t0 + ((px - m.left) / plotW) * (t1 - t0)));
        });
        overlay.addEventListener('pointerleave', hide);
        overlay.addEventListener('focus', () => {
            focusRing.hidden = !overlay.matches(':focus-visible'); // keyboard focus only
            show(index < 0 ? 0 : index);
        });
        overlay.addEventListener('blur', () => { focusRing.hidden = true; hide(); });
        overlay.addEventListener('keydown', e => {
            if (e.key in moves) show(index + moves[e.key]);
            else if (e.key === 'Home') show(0);
            else if (e.key === 'End') show(times.length - 1);
            else if (e.key === 'Escape') hide();
            else return;
            e.preventDefault();
        });
    }

    function render(): void {
        const metric = METRICS[metricKey];
        renderChart(metric);
        renderNote(metric);
        renderTable(metric);
    }

    document.querySelectorAll<HTMLInputElement>('input[name="metric"]').forEach(input =>
        input.addEventListener('change', () => { metricKey = input.value as MetricKey; render(); }));

    let lastWidth = 0;
    new ResizeObserver(() => {
        if (chartEl.clientWidth !== lastWidth) {
            lastWidth = chartEl.clientWidth;
            requestAnimationFrame(() => renderChart(METRICS[metricKey]));
        }
    }).observe(chartEl);

    renderLegend();
    render();
}

// The chart is only on the front page, and only when there is forecast data.
const dataEl = document.getElementById('forecast-data');
if (dataEl) init(dataEl);

export {};
