// Hourly forecast chart for the front page (Views/Home/Index.cshtml).
// Reads the JSON in #forecast-data (ForecastChartData) and draws one line per source,
// labelled with the source's Title. One measure at a time: a single y-axis.

import { byId, renderChart, renderLegend, renderOnResize, renderTable, timeFormats, type ChartLine } from './line-chart.js';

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

// ---------- measures ----------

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

// ---------- the chart ----------

function init(dataEl: HTMLElement): void {
    const data = JSON.parse(dataEl.textContent ?? '{}') as ForecastChartData;
    const chartEl = byId<HTMLDivElement>('forecast-chart');
    const legendEl = byId<HTMLUListElement>('forecast-legend');
    const tableEl = byId<HTMLTableElement>('forecast-table');
    const noteEl = byId<HTMLDivElement>('forecast-note');
    const times = timeFormats(data.timeZone);

    let metric = METRICS.temperature;

    const lines = (): ChartLine[] => data.series.map(s => ({
        title: s.title,
        color: `var(--series-${s.colorSlot})`,
        points: s.points.map(p => ({ t: p.t, value: metric.value(p), intervalHours: p.intervalHours })),
    }));

    const drawChart = (): void => renderChart(chartEl, lines(), {
        ariaLabel: `Hourly ${metric.label.toLowerCase()} forecast from ${data.series.length} source(s). The same values are in the table below.`,
        times, endLabels: true,
        unit: metric.unit, digits: metric.digits, fromZero: metric.fromZero, max: metric.max,
    });

    // The measure's own note (e.g. how precipitation is counted; hidden when it has none) and the table.
    function renderDetails(): void {
        noteEl.textContent = metric.note ?? '';
        noteEl.hidden = !metric.note;
        renderTable(tableEl, lines(), metric.label, metric, times);
    }

    document.querySelectorAll<HTMLInputElement>('input[name="metric"]').forEach(input =>
        input.addEventListener('change', () => {
            metric = METRICS[input.value as MetricKey];
            drawChart();
            renderDetails();
        }));

    renderLegend(legendEl, lines());
    renderOnResize(chartEl, drawChart);
    renderDetails();
}

// The chart is only on the front page, and only when there is forecast data.
const dataEl = document.getElementById('forecast-data');
if (dataEl) init(dataEl);
