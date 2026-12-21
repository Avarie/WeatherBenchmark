// Admin page (Views/Admin/Index.cshtml).
// "Front page" section: the source checkboxes only matter for "Only the selected sources", so they are greyed out otherwise.

const form = document.getElementById('front-page-form') as HTMLFormElement | null;

if (form) {
    const boxes = form.querySelectorAll<HTMLInputElement>('#current-source-list input');
    const selectedMode = form.querySelector<HTMLInputElement>('#mode-selected');
    const sync = () => boxes.forEach(box => { box.disabled = !selectedMode?.checked; });

    form.querySelectorAll<HTMLInputElement>('input[name="mode"]').forEach(radio => radio.addEventListener('change', sync));
    sync();
}

// Forms with data-confirm (e.g. deleting a location) ask before they are sent.
document.querySelectorAll<HTMLFormElement>('form[data-confirm]').forEach(f => f.addEventListener('submit', e => {
    if (!confirm(f.dataset.confirm ?? 'Are you sure?'))
        e.preventDefault();
}));

export {};
