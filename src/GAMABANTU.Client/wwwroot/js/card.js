// Reads a student card on this device with Tesseract. The photo is never sent anywhere to be read.
const root = new URL('../vendor/tesseract/', import.meta.url).href;
let loading, canvas;

function reader() {
    return loading ??= (async () => {
        const { default: tesseract } = await import(root + 'tesseract.esm.min.js');
        return tesseract.createWorker('eng', 1, {
            workerPath: root + 'worker.min.js', corePath: root + 'tesseract-core-simd-lstm.wasm.js', langPath: root.slice(0, -1),
        });
    })();
}

function stop() {
    loading?.then(w => w.terminate()).catch(() => {});
    loading = undefined; // Try again next time.
}

const small = () => {
    const scale = Math.min(1, 900 / Math.max(canvas.width, canvas.height));
    const out = document.createElement('canvas');
    out.width = Math.round(canvas.width * scale);
    out.height = Math.round(canvas.height * scale);
    out.getContext('2d').drawImage(canvas, 0, 0, out.width, out.height);
    return out.toDataURL('image/jpeg', 0.85);
};

/** Takes the chosen photo. Null when the browser can't open it. */
export async function open(input) {
    const file = input.files[0];
    input.value = ''; // So the same photo can be chosen again.
    if (!file) return null;
    try {
        const image = await createImageBitmap(file);
        const scale = Math.min(2, 1600 / Math.max(image.width, image.height));
        canvas = document.createElement('canvas');
        canvas.width = Math.round(image.width * scale);
        canvas.height = Math.round(image.height * scale);
        canvas.getContext('2d').drawImage(image, 0, 0, canvas.width, canvas.height);
        image.close();
        return small();
    } catch {
        return null;
    }
}

/** Reads the text, and covers anything that looks like a bank card number. Throws when reading isn't possible. */
export async function read() {
    let timer;
    const late = new Promise((_, fail) => timer = setTimeout(() => fail(new Error('Too slow')), 45_000));
    try {
        const { data } = await Promise.race([reader().then(w => w.recognize(canvas, {}, { text: true, blocks: true })), late]);
        const pen = canvas.getContext('2d');
        for (const line of (data.blocks ?? []).flatMap(b => b.paragraphs).flatMap(p => p.lines)) {
            if (line.text.includes('/') || line.text.replace(/\D/g, '').length < 13) continue;
            const { x0, y0, x1, y1 } = line.bbox;
            pen.fillRect(x0 - 8, y0 - 8, x1 - x0 + 16, y1 - y0 + 16);
        }
        return { text: data.text, photo: small() };
    } catch (e) {
        stop();
        throw e;
    } finally {
        clearTimeout(timer);
    }
}

/** Frees the memory. The reader is large. */
export function close() {
    canvas = undefined;
    stop();
}
