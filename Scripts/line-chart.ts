// Draws a time series line chart: axes, lines, crosshair with tooltip (mouse and keyboard), plus its
// legend and table. Used by forecast-chart.ts and past-charts.ts, which turn their data into ChartLines.

// ---------- what a chart is made of ----------

export interface ChartPoint {
    /** Unix ms. */
    t: number;
    value: number | null;
    /** Hours the value stands for: a longer gap before the next point breaks the line. */
    intervalHours: number;
}

export interface ChartLine {
    title: string;
    /** CSS colour, e.g. var(--series-1). */
    color: string;
    /** Dash pattern; solid when left out. Tells apart lines of the same colour. */
    dash?: DashStyle;
    /** 0-1; opaque when left out. */
    opacity?: number;
    points: ChartPoint[];
}

export type DashStyle = 'solid' | 'dashed' | 'dotted' | 'dash-dot';

export interface ValueFormat {
    unit: string;
    digits: number;
}

export interface ChartOptions extends ValueFormat {
    ariaLabel: string;
    times: TimeFormats;
    /** Start the y-axis at 0. */
    fromZero?: boolean;
    /** Fixed top of the y-axis. */
    max?: number;
    /** Write the titles at the line ends. */
    endLabels?: boolean;
    /** Fixed range of the time axis (Unix ms); from the first to the last point when left out. */
    timeRange?: [number, number];
    /** Values the y-axis must cover, so that several charts share one scale; the lines' own when left out. */
    valueRange?: [number, number];
    /** What the tooltip shows under the time; one row per line when left out. */
    tooltipBody?: (t: number) => Node;
}

export interface TimeFormats {
    timeZone: string;
    /** "Sun 20" */
    day: Intl.DateTimeFormat;
    /** "20 Dec", for ranges where a day number alone is ambiguous. */
    date: Intl.DateTimeFormat;
    /** "Sun 20 Dec, 18:00" */
    full: Intl.DateTimeFormat;
    localHour: (t: number) => number;
}

interface Scale {
    lo: number;
    hi: number;
    ticks: number[];
    step: number;
}

const SVG_NS = 'http://www.w3.org/2000/svg';
const HOUR = 3600000;

/** stroke: SVG stroke-dasharray (round line caps make each dash 2px longer). key: the same look for the legend key. */
const DASHES: Record<DashStyle, { stroke: string; key: (color: string) => string }> = {
    'solid': { stroke: 'none', key: c => c },
    'dashed': { stroke: '6 6', key: c => `linear-gradient(90deg, ${c} 0 7px, transparent 7px 11px, ${c} 11px)` },
    'dotted': { stroke: '0.1 5', key: c => `repeating-linear-gradient(90deg, ${c} 0 2px, transparent 2px 5px)` },
    'dash-dot': { stroke: '7 5 0.1 5', key: c => `linear-gradient(90deg, ${c} 0 8px, transparent 8px 12px, ${c} 12px 14px, transparent 14px)` },
};

export const DASH_STYLES = Object.keys(DASHES) as DashStyle[];

// ---------- small helpers ----------

export function byId<T extends HTMLElement>(id: string): T {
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

/** Line key: a short stroke that looks like the line; text stays in the text inks. */
export function lineKey(line: ChartLine): HTMLSpanElement {
    const key = document.createElement('span');
    key.className = 'viz-key';
    key.style.setProperty('--key', DASHES[line.dash ?? 'solid'].key(line.color));
    return key;
}

export const format = (value: number | null | undefined, { unit, digits }: ValueFormat): string =>
    value == null ? '—' : `${value.toFixed(digits)} ${unit}`;

/** Times are shown in the location's time zone, not the viewer's; UTC when the browser doesn't know the zone. */
export function timeFormats(timeZone: string): TimeFormats {
    timeZone ||= 'UTC';
    try { new Intl.DateTimeFormat(undefined, { timeZone }); } catch { timeZone = 'UTC'; }
    // en-GB, 24-hour: the same style as the server-rendered cards.
    const hour = new Intl.DateTimeFormat('en-GB', { timeZone, hour: '2-digit', hourCycle: 'h23' });
    return {
        timeZone,
        day: new Intl.DateTimeFormat('en-GB', { timeZone, weekday: 'short', day: 'numeric' }),
        date: new Intl.DateTimeFormat('en-GB', { timeZone, day: 'numeric', month: 'short' }),
        full: new Intl.DateTimeFormat('en-GB', {
            timeZone, weekday: 'short', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
        }),
        localHour: t => Number(hour.formatToParts(t).find(p => p.type === 'hour')?.value),
    };
}

/** Every time that has a point, in order. */
const allTimes = (lines: ChartLine[]): number[] =>
    [...new Set(lines.flatMap(l => l.points.map(p => p.t)))].sort((a, b) => a - b);

export const valuesByTime = (line: ChartLine): Map<number, number | null> =>
    new Map(line.points.map(p => [p.t, p.value] as const));

/** Lowest and highest value of the lines; null when they have no values. */
export function valueRange(lines: ChartLine[]): [number, number] | null {
    let range: [number, number] | null = null;
    for (const line of lines) {
        for (const { value } of line.points) {
            if (value == null) continue;
            range = range ? [Math.min(range[0], value), Math.max(range[1], value)] : [value, value];
        }
    }
    return range;
}

function niceScale(min: number, max: number, options: ChartOptions): Scale {
    if (options.fromZero) min = Math.min(0, min);
    if (options.max != null) max = options.max;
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

// ---------- legend and table ----------

/** One entry per line; hidden for a single line. */
export function renderLegend(legendEl: HTMLUListElement, lines: ChartLine[]): void {
    legendEl.replaceChildren();
    legendEl.hidden = lines.length < 2;
    if (legendEl.hidden) return;
    for (const line of lines) {
        const li = document.createElement('li');
        const name = document.createElement('span');
        name.textContent = line.title;
        li.append(lineKey(line), name);
        legendEl.append(li);
    }
}

export function renderTable(
    tableEl: HTMLTableElement, lines: ChartLine[], label: string, valueFormat: ValueFormat, times: TimeFormats,
): void {
    tableEl.replaceChildren();
    const caption = tableEl.createCaption();
    caption.textContent = `${label} (${valueFormat.unit}), times in ${times.timeZone}`;

    const headRow = tableEl.createTHead().insertRow();
    for (const text of ['Time', ...lines.map(l => l.title)]) {
        const th = document.createElement('th');
        th.scope = 'col';
        th.textContent = text;
        headRow.append(th);
    }

    const columns = lines.map(valuesByTime);
    const body = tableEl.createTBody();
    for (const t of allTimes(lines)) {
        const row = body.insertRow();
        const th = document.createElement('th');
        th.scope = 'row';
        th.textContent = times.full.format(t);
        row.append(th);
        for (const values of columns) row.insertCell().textContent = format(values.get(t), valueFormat);
    }
}

// ---------- chart ----------

/** Path data of a line, broken where a value is missing or the next point is too far away. */
function linePath(points: ChartPoint[], x: (t: number) => number, y: (v: number) => number): string {
    let d = '';
    let previous: ChartPoint | null = null;
    for (const p of points) {
        if (p.value == null) { previous = null; continue; }
        const at = `${x(p.t).toFixed(1)},${y(p.value).toFixed(1)}`;
        const maxGap = previous ? Math.max(2, previous.intervalHours, p.intervalHours) * HOUR : 0;
        // "h0": a point with no neighbours is still drawn, as a dot.
        d += previous && p.t - previous.t <= maxGap ? `L${at}` : `M${at}h0`;
        previous = p;
    }
    return d;
}

/** Draws the chart into chartEl, replacing what was there, at its current width. */
export function renderChart(chartEl: HTMLElement, lines: ChartLine[], options: ChartOptions): void {
    chartEl.replaceChildren();

    const times = allTimes(lines);
    const range = options.valueRange ?? valueRange(lines);
    if (!times.length || !range) return;

    const width = Math.max(chartEl.clientWidth, 320);
    const height = 320;
    const root = svg('svg', { viewBox: `0 0 ${width} ${height}`, height, role: 'img', 'aria-label': options.ariaLabel });
    chartEl.append(root);

    // Room on the right for the direct labels (titles at the line ends).
    let labelWidth = 0;
    if (options.endLabels) {
        const probe = svg('text');
        root.append(probe);
        for (const line of lines) {
            probe.textContent = line.title;
            labelWidth = Math.max(labelWidth, probe.getComputedTextLength());
        }
        probe.remove();
    }

    const m = { top: 28, right: options.endLabels ? Math.min(labelWidth + 30, width * 0.35) : 16, bottom: 28, left: 44 };
    const plotW = width - m.left - m.right;
    const plotH = height - m.top - m.bottom;

    const scale = niceScale(range[0], range[1], options);
    const [t0, t1] = options.timeRange ?? [times[0], times[times.length - 1]];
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
    unitLabel.textContent = options.unit;
    root.append(unitLabel);

    // X-axis: one tick per local midnight, thinned so labels don't collide.
    const midnights: number[] = [];
    for (let t = Math.ceil(t0 / HOUR) * HOUR; t <= t1; t += HOUR) {
        if (options.times.localHour(t) === 0) midnights.push(t);
    }
    const every = Math.max(1, Math.ceil(64 / (plotW / Math.max(1, (t1 - t0) / 86400000))));
    const tickFormat = t1 - t0 > 32 * 86400000 ? options.times.date : options.times.day; // over a month: with the month
    midnights.forEach((t, i) => {
        if (i % every) return;
        root.append(svg('line', { x1: x(t), x2: x(t), y1: m.top + plotH, y2: m.top + plotH + 4 }, { stroke: 'var(--axis)' }));
        const label = svg('text', { x: x(t), y: m.top + plotH + 18, 'text-anchor': 'middle' }, { fill: 'var(--text-secondary)' });
        label.textContent = tickFormat.format(t);
        root.append(label);
    });

    // Lines: 2px.
    for (const line of lines) {
        root.append(svg('path', { d: linePath(line.points, x, y), fill: 'none', 'stroke-linejoin': 'round', 'stroke-linecap': 'round' },
            { stroke: line.color, strokeWidth: '2px', strokeDasharray: DASHES[line.dash ?? 'solid'].stroke, opacity: String(line.opacity ?? 1) }));
    }

    if (options.endLabels) {
        // At each line's last value, nudged apart so they don't overlap.
        const ends = lines.map(line => {
            const last = [...line.points].reverse().map(p => p.value).find((v): v is number => v != null);
            return { line, y: last != null ? y(last) : m.top };
        }).sort((a, b) => a.y - b.y);
        for (let i = 1; i < ends.length; i++) ends[i].y = Math.max(ends[i].y, ends[i - 1].y + 16);
        const overflow = ends.length ? ends[ends.length - 1].y - (m.top + plotH) : 0;
        if (overflow > 0) ends.forEach(e => { e.y -= overflow; });
        for (const e of ends) {
            const lx = m.left + plotW + 8;
            root.append(svg('line', { x1: lx, x2: lx + 12, y1: e.y, y2: e.y }, { stroke: e.line.color, strokeWidth: '2px', strokeLinecap: 'round' }));
            const label = svg('text', { x: lx + 18, y: e.y, 'dominant-baseline': 'middle' }, { fill: 'var(--text-primary)' });
            label.textContent = e.line.title;
            root.append(label);
        }
    }

    // Hover / keyboard layer: crosshair snaps to the nearest time with data, tooltip lists every line.
    const crosshair = svg('line', { y1: m.top, y2: m.top + plotH, visibility: 'hidden' }, { stroke: 'var(--axis)', strokeWidth: '1px' });
    const dots = svg('g');
    root.append(crosshair, dots);

    const overlay = svg('rect', {
        x: m.left, y: m.top, width: plotW, height: plotH, fill: 'transparent', tabindex: 0,
        class: 'viz-overlay', 'aria-label': `${options.ariaLabel} Use the left and right arrow keys to read values.`,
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

    const byTime = lines.map(line => ({ line, values: valuesByTime(line) }));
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
        head.textContent = options.times.full.format(t);
        tooltip.append(head);

        for (const { line, values } of byTime) {
            const v = values.get(t);
            if (v != null) {
                dots.append(svg('circle', { cx, cy: y(v), r: 4 }, { fill: line.color, stroke: 'var(--surface-1)', strokeWidth: '2px', opacity: String(line.opacity ?? 1) }));
            }
            if (options.tooltipBody) continue;
            const row = document.createElement('div');
            row.className = 'viz-tooltip-row';
            const value = document.createElement('strong');
            value.textContent = format(v, options);
            const name = document.createElement('span');
            name.textContent = line.title;
            row.append(lineKey(line), value, name);
            tooltip.append(row);
        }
        if (options.tooltipBody) tooltip.append(options.tooltipBody(t));

        tooltip.hidden = false;
        const tipW = tooltip.offsetWidth;
        tooltip.style.left = `${cx + 12 + tipW > width ? Math.max(0, cx - 12 - tipW) : cx + 12}px`;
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

/** Calls render now and whenever the element's width changes. */
export function renderOnResize(chartEl: HTMLElement, render: () => void): void {
    render();
    let lastWidth = chartEl.clientWidth;
    new ResizeObserver(() => {
        if (chartEl.clientWidth !== lastWidth) {
            lastWidth = chartEl.clientWidth;
            requestAnimationFrame(render);
        }
    }).observe(chartEl);
}
