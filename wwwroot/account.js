const params = new URLSearchParams(location.hash.slice(1));
const closureToken = params.get('close');
const resetToken = params.get('reset');
const verificationToken = params.get('verify');
history.replaceState(null, '', location.pathname);

const heading = document.querySelector('#account-heading');
const form = document.querySelector('#account-form');
const input = document.querySelector('#account-value');
const label = document.querySelector('#account-label');
const submit = document.querySelector('#account-submit');
const status = document.querySelector('#account-status');

async function accountRequest(endpoint, body) {
    submit.disabled = true;
    status.textContent = '';
    try {
        const response = await fetch('/api/account/' + endpoint, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(body)
        });
        const result = await response.json().catch(() => ({}));
        status.textContent = result.message || 'The request could not be completed. Try again later.';
        return response.ok;
    } catch {
        status.textContent = 'The connection failed. Try again.';
        return false;
    } finally {
        submit.disabled = false;
    }
}

if (closureToken) {
    heading.textContent = 'Permanently close your HackForge account';
    label.textContent = 'Type CLOSE to confirm';
    input.type = 'text';
    input.pattern = 'CLOSE';
    submit.textContent = 'Close account';
} else if (verificationToken) {
    heading.textContent = 'Verify your email';
    label.hidden = true;
    input.hidden = true;
    input.required = false;
    submit.textContent = 'Verify email';
} else if (resetToken) {
    heading.textContent = 'Choose a new password';
    label.textContent = 'New password';
    input.type = 'password';
    input.minLength = 8;
    input.maxLength = 1024;
    input.autocomplete = 'new-password';
    submit.textContent = 'Change password';
} else {
    heading.textContent = 'Reset your password';
}

form.addEventListener('submit', async event => {
    event.preventDefault();
    if (closureToken) {
        if (await accountRequest('close', { token: closureToken })) {
            localStorage.removeItem('hf_token');
            localStorage.removeItem('hf_user');
            form.hidden = true;
        }
    } else if (verificationToken) {
        if (await accountRequest('verify', { token: verificationToken })) form.hidden = true;
    } else if (resetToken) {
        if (await accountRequest('reset', { token: resetToken, password: input.value })) {
            input.value = '';
            localStorage.removeItem('hf_token');
            localStorage.removeItem('hf_user');
            form.hidden = true;
        }
    } else {
        if (await accountRequest('request-reset', { email: input.value })) form.hidden = true;
    }
});
