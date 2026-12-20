// Loaded on every page (Views/Shared/_Layout.cshtml).

// A <select data-submit-on-change> submits its form as soon as a new option is picked
// (e.g. the location picker in the header), so no separate button is needed.
document.querySelectorAll<HTMLSelectElement>('select[data-submit-on-change]').forEach(select =>
    select.addEventListener('change', () => select.form?.requestSubmit()));

export {};
