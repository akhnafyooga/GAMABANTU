// The map, drawn with Leaflet and OpenStreetMap. Loaded only on pages that show one.
const root = new URL('../vendor/leaflet/', import.meta.url);
const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
let loading;

function leaflet() {
    return loading ??= new Promise((done, fail) => {
        const css = document.createElement('link');
        css.rel = 'stylesheet';
        css.href = new URL('leaflet.css', root);
        const js = document.createElement('script');
        js.src = new URL('leaflet.js', root);
        let left = 2;
        css.onload = js.onload = () => { if (--left === 0) done(window.L); };
        css.onerror = js.onerror = () => {
            loading = undefined; // Try again next time.
            css.remove();
            js.remove();
            fail(new Error('Map not loaded'));
        };
        document.head.append(css, js);
    });
}

async function open(el, view, options, dotnet) {
    const L = await leaflet();
    const map = L.map(el, { zoomAnimation: !calm, fadeAnimation: !calm, markerZoomAnimation: !calm, scrollWheelZoom: false, ...options(L) });
    map.attributionControl.setPrefix(false);
    let shown = false, missed = 0;
    L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
        maxZoom: 19,
        attribution: '&copy; <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener">OpenStreetMap</a>',
    })
        .on('tileload', () => { shown = true; })
        .on('tileerror', () => { if (!shown && ++missed === 3) dotnet.invokeMethodAsync('MapFailed').catch(() => { }); })
        .addTo(map);
    map.setView([view.lat, view.lng], view.zoom);
    const resize = new ResizeObserver(() => map.invalidateSize({ animate: false }));
    resize.observe(el);
    return { L, map, close() { resize.disconnect(); map.remove(); } };
}

const label = (L, name, html) => L.divIcon({ className: name, html, iconSize: [0, 0] });
// The tip of the pin is the place.
const pinIcon = L => L.divIcon({ className: 'map-pin', html: '<span></span>', iconSize: [34, 44], iconAnchor: [17, 43] });

/** Post a task: tap or drag to place the pin. */
export async function picker(el, start, view, dotnet) {
    const { L, map, close } = await open(el, view, () => ({}), dotnet);
    let pin, doubt;
    const tell = p => dotnet.invokeMethodAsync('PinMoved', p.lat, p.lng);
    const clearDoubt = () => { doubt?.remove(); doubt = null; };

    function put(lat, lng) {
        if (!pin) {
            pin = L.marker([lat, lng], { icon: pinIcon(L), draggable: true, autoPan: true, keyboard: false, alt: 'Task place' }).addTo(map);
            pin.on('dragstart', clearDoubt);
            pin.on('dragend', () => tell(pin.getLatLng()));
        }
        pin.setLatLng([lat, lng]);
    }

    map.on('click', e => { clearDoubt(); put(e.latlng.lat, e.latlng.lng); tell(e.latlng); });
    if (start) put(start.lat, start.lng);

    return {
        place(lat, lng, accuracy) {
            put(lat, lng);
            clearDoubt();
            if (accuracy) doubt = L.circle([lat, lng], { radius: accuracy, className: 'map-area', interactive: false }).addTo(map);
            const target = doubt ? doubt.getBounds() : L.latLng(lat, lng).toBounds(250);
            if (calm) map.fitBounds(target, { maxZoom: 17 });
            else map.flyToBounds(target, { maxZoom: 17, duration: 0.6 });
        },
        close,
    };
}

/** Task pages: the exact pin, or a circle when it is private. One finger scrolls the page on phones. */
export async function viewer(el, point, radius, dotnet) {
    const { L, map, close } = await open(el, { ...point, zoom: radius ? 15 : 17 }, L => ({ dragging: !L.Browser.mobile }), dotnet);
    if (radius) L.circle([point.lat, point.lng], { radius, className: 'map-area', interactive: false }).addTo(map);
    else L.marker([point.lat, point.lng], { icon: pinIcon(L), interactive: false, keyboard: false }).addTo(map);
    return { close };
}

/** Find jobs: one label per area. */
export async function jobs(el, view, dotnet) {
    const { L, map, close } = await open(el, view, () => ({}), dotnet);
    const layer = L.layerGroup().addTo(map);
    let me, fitted = '';
    return {
        show(areas, selected, position) {
            layer.clearLayers();
            for (const a of areas) {
                const on = a.key === selected;
                const text = document.createElement('span');
                text.textContent = a.label;
                L.marker([a.lat, a.lng], { icon: label(L, on ? 'map-label on' : 'map-label', text.outerHTML), title: a.title, alt: a.title, zIndexOffset: on ? 1000 : 0 })
                    .on('click', () => dotnet.invokeMethodAsync('AreaPicked', a.key))
                    .addTo(layer);
            }
            me?.remove();
            me = position ? L.marker([position.lat, position.lng], { icon: label(L, 'map-me', '<span></span>'), interactive: false, keyboard: false }).addTo(map) : null;

            const key = areas.map(a => a.key).join() + (position ? '+me' : '');
            if (key === fitted || !areas.length) return;
            fitted = key;
            const points = areas.map(a => [a.lat, a.lng]);
            // Someone far away would zoom the map out until the jobs are unreadable.
            if (position && map.distance(position, points[0]) < 10_000) points.push([position.lat, position.lng]);
            map.fitBounds(points, { padding: [40, 40], maxZoom: 16, animate: !calm });
        },
        close,
    };
}

/** Asks the phone once. Only called from a button. */
export function locate() {
    return new Promise(done => {
        if (!navigator.geolocation) return done({ status: 'unavailable' });
        navigator.geolocation.getCurrentPosition(
            p => done({ status: 'ok', lat: p.coords.latitude, lng: p.coords.longitude, accuracy: p.coords.accuracy }),
            e => done({ status: e.code === 1 ? 'denied' : 'unavailable' }),
            { enableHighAccuracy: true, timeout: 10_000, maximumAge: 30_000 });
    });
}
