// Google Identity Services. Loaded only on the login and sign-up pages.
let loading;
const load = () => loading ??= new Promise((done, fail) => {
    const script = document.createElement('script');
    script.src = 'https://accounts.google.com/gsi/client?hl=en';
    script.async = true;
    script.onload = done;
    script.onerror = () => { loading = undefined; script.remove(); fail(new Error('Google did not load.')); };
    document.head.append(script);
});

export async function show(box, clientId, signUp, page) {
    await load();
    const google = window.google.accounts.id;
    google.initialize({ client_id: clientId, callback: answer => page.invokeMethodAsync('Chosen', answer.credential) });
    google.renderButton(box, {
        theme: 'outline', size: 'large', shape: 'pill',
        text: signUp ? 'signup_with' : 'signin_with',
        width: Math.min(400, Math.max(200, box.clientWidth)),
    });
}
