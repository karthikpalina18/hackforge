const status = document.getElementById('googleStatus');
const form = document.getElementById('linkGoogle');
const password = document.getElementById('linkPassword');
const button = form.querySelector('button');

async function finishGoogleSignIn(existingPassword = null) {
    button.disabled = true;
    try {
        const response = await fetch('/api/auth/google/session', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ password: existingPassword })
        });
        const data = await response.json().catch(() => null);
        if (!response.ok) {
            form.hidden = !data?.requiresPassword;
            if (data?.requiresPassword) password.focus();
            status.textContent = data?.message || (response.status === 429 ? 'Too many attempts. Try again in a few minutes.' : 'Google sign-in is unavailable. Return to HackForge and try again.');
            return;
        }
        localStorage.setItem('hf_token', data.token);
        localStorage.setItem('hf_user', JSON.stringify(data.user));
        location.replace('/');
    } catch {
        status.textContent = 'Could not reach HackForge. Return to the home page and try again.';
    } finally {
        button.disabled = false;
    }
}

form.addEventListener('submit', event => {
    event.preventDefault();
    const value = password.value;
    password.value = '';
    finishGoogleSignIn(value);
});

const failure = new URLSearchParams(location.search).get('error');
if (failure) {
    status.textContent = failure === 'disabled' ? 'Google sign-in is unavailable on this address.' : 'Google sign-in did not complete. Return to HackForge and try again.';
} else {
    finishGoogleSignIn();
}
