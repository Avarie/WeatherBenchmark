// Location form (Views/Admin/EditLocation.cshtml), "Find a city":
// searches places by name (AdminController.FindPlace, Open-Meteo Geocoding API) and fills
// Name, CountryCode, CountryName, Latitude, Longitude and TimeZoneId from the one picked. Nothing is saved until the form is.

interface Place {
    name: string;
    region: string | null;
    country: string | null;
    countryCode: string | null;
    latitude: number;
    longitude: number;
    timeZone: string | null;
    population: number | null;
}

const search = document.getElementById('place-search') as HTMLFormElement | null;

if (search) {
    const input = search.querySelector<HTMLInputElement>('#place-name')!;
    const button = search.querySelector<HTMLButtonElement>('button[type="submit"]')!;
    const status = search.querySelector<HTMLElement>('#place-status')!;
    const list = search.querySelector<HTMLUListElement>('#place-results')!;
    const field = (id: string) => document.getElementById(id) as HTMLInputElement;

    const show = (message: string) => { status.textContent = message; };
    const clearResults = () => { list.replaceChildren(); list.hidden = true; };

    const describe = (place: Place) => {
        const where = [place.region, place.country].filter(Boolean).join(', ');
        const facts = [`${place.latitude}, ${place.longitude}`, place.timeZone ?? 'no time zone'];
        if (place.population) facts.push(`pop. ${place.population.toLocaleString('en-US')}`);
        return { where, facts: facts.join(' · ') };
    };

    const pick = (place: Place) => {
        field('Name').value = place.name;
        field('CountryCode').value = place.countryCode ?? '';
        field('CountryName').value = place.country ?? '';
        field('Latitude').value = String(place.latitude);
        field('Longitude').value = String(place.longitude);
        if (place.timeZone) field('TimeZoneId').value = place.timeZone;

        clearResults();
        const { where } = describe(place);
        show(`Filled in ${place.name}${where ? `, ${where}` : ''}. Check the values, then save.`);
        field('Name').focus();
    };

    const render = (places: Place[]) => {
        clearResults();
        for (const place of places) {
            const { where, facts } = describe(place);
            const choice = document.createElement('button');
            choice.type = 'button';
            const title = document.createElement('span');
            title.textContent = where ? `${place.name}, ${where}` : place.name;
            const details = document.createElement('small');
            details.textContent = facts;
            choice.append(title, details);
            choice.addEventListener('click', () => pick(place));

            const item = document.createElement('li');
            item.append(choice);
            list.append(item);
        }
        list.hidden = places.length === 0;
    };

    search.addEventListener('submit', async event => {
        event.preventDefault();
        const name = input.value.trim();
        if (name.length < 2) {
            clearResults();
            show('Type at least 2 letters.');
            return;
        }

        button.disabled = true;
        show('Searching…');
        try {
            const response = await fetch(`${search.dataset.url}?name=${encodeURIComponent(name)}`,
                { headers: { Accept: 'application/json' } });
            const body = await response.json().catch(() => null);
            if (!response.ok) {
                clearResults();
                show(body?.error ?? 'The search failed. Enter the values by hand.');
                return;
            }

            const places = body as Place[];
            render(places);
            show(places.length === 0
                // The search runs in English: names in other scripts (e.g. Київ) are not matched.
                ? `Nothing found for "${name}". Try the English name, e.g. Kyiv.`
                : `${places.length} found. Pick one to fill in the form.`);
        } catch {
            clearResults();
            show('The search failed. Enter the values by hand.');
        } finally {
            button.disabled = false;
        }
    });

    search.hidden = false;
}

export {};
