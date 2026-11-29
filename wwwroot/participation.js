const participation = (() => {
    const byId = id => document.getElementById(id);
    const passDialog = byId('passDialog');
    const passList = byId('passList');
    const passStatus = byId('passStatus');
    const activeQrUrls = new Set();
    let passView = 0;

function clearPasses() {
        activeQrUrls.forEach(url => URL.revokeObjectURL(url));
        activeQrUrls.clear();
        passList.replaceChildren();
    }

    passDialog.addEventListener('close', () => {
        if (passDialog.open) return;
        passView++;
        clearPasses();
    });

    function eventDate(value) {
        if (!value) return '';
        const utc = /(?:Z|[+-]\d{2}:\d{2})$/i.test(value) ? value : value + 'Z';
        const date = new Date(utc);
        if (!Number.isFinite(date.getTime())) return '';
        return new Intl.DateTimeFormat(undefined, {
            weekday: 'short', month: 'short', day: 'numeric', year: 'numeric',
            hour: 'numeric', minute: '2-digit', timeZoneName: 'short'
        }).format(date);
    }
    async function emailPass(id) {
        try {
            const { status } = await request(`/hackathons/${id}/pass/email`, { method: 'POST' });
            return {
                sent: 'The pass was emailed to your account address.',
                captured: 'The pass email was saved to the local demo mailbox.',
                disabled: 'Email is unavailable. You can download your pass here.'
            }[status];
        } catch (error) {
            return error.message;
        }
    }

    async function openPasses(registration = null) {
        const view = ++passView;
        const accountToken = token;
        const isCurrent = () => passDialog.open && passView === view && token === accountToken;
        clearPasses();
        passStatus.textContent = 'Loading passes...';
        if (!passDialog.open) passDialog.showModal();

        try {
            const passes = await request('/registrations/me');
            if (!isCurrent()) return;
            passStatus.textContent = passes.length ? '' : 'Register for a hackathon to receive your first pass.';
            if (registration) {
                const emailMessages = {
                    sent: 'Your QR pass was emailed to your account address.',
                    captured: 'Your QR pass email was saved to the local demo mailbox.',
                    failed: 'Email delivery failed. Download your QR or try sending it again.',
                    disabled: 'Email is unavailable. Download your QR here.'
                };
                passStatus.textContent = 'Registered. ' + (emailMessages[registration.emailStatus] || emailMessages.disabled);
            }
            for (const pass of passes) {
                const card = document.createElement('article');
                card.className = 'pass-card';
                card.innerHTML = `<div class="ticket-kicker">HACKFORGE · ENTRY TICKET</div>
                    <h3>${esc(pass.title)}</h3>
                    ${pass.startDate ? `<p>Starts ${esc(eventDate(pass.startDate))}</p>` : ''}
                    ${pass.endDate ? `<p>Ends ${esc(eventDate(pass.endDate))}</p>` : ''}
                    <p>${esc(pass.location)} · ${pass.checkedInAt ? 'Checked in' : 'Registered'}</p>
                    <img hidden alt="Check-in QR code for ${esc(pass.title)}">
                    <p>Ticket HF-${esc(pass.hackathonId)}-${esc(pass.code.slice(-8))}</p><p>Manual check-in code <code>${esc(pass.code)}</code></p>
                    <div class="hackathon-actions"><a class="button" download="HackForge-entry-ticket.png" hidden>Download QR</a>
                    <button type="button" class="outline">Email pass</button></div>`;
                const email = card.querySelector('button');
                email.addEventListener('click', async () => {
                    email.disabled = true;
                    const status = await emailPass(pass.hackathonId);
                    if (isCurrent()) passStatus.textContent = status;
                    email.disabled = false;
                });
                passList.append(card);
                loadQr(pass.hackathonId, card, accountToken, isCurrent);
            }

        } catch (error) {
            if (isCurrent()) passStatus.textContent = error.message;
        }
    }

    async function loadQr(id, card, accountToken, isCurrent) {
        try {
            const response = await fetch(`/api/hackathons/${id}/pass/qr`, {
                headers: { Authorization: 'Bearer ' + accountToken }
            });
            if (!response.ok) throw new Error('QR unavailable.');
            const png = await response.blob();
            if (!isCurrent()) return;
            const url = URL.createObjectURL(png);
            activeQrUrls.add(url);
            const image = card.querySelector('img');
            const download = card.querySelector('a');
            image.src = url;
            download.href = url;
            image.hidden = false;
            download.hidden = false;
        } catch {
            if (!isCurrent()) return;
            const notice = document.createElement('p');
            notice.textContent = 'QR unavailable. Use the pass code below.';
            card.querySelector('code').before(notice);
        }
    }

    async function collectRegistrationAnswers(policy) {
        if (!policy.questions.length && !policy.requiresApproval) return [];
        const dialog = document.getElementById('registrationDialog');
        const fields = dialog.querySelector('#registrationQuestions');
        fields.replaceChildren(...policy.questions.map(question => {
            const label = document.createElement('label');
            label.textContent = question;
            const answer = document.createElement('textarea');
            answer.required = true;
            answer.maxLength = 700;
            label.append(answer);
            return label;
        }));
        dialog.querySelector('p').textContent = policy.requiresApproval
            ? 'Your QR ticket will be issued after an organizer approves your application.' : '';
        dialog.querySelector('#submitRegistration').textContent = policy.requiresApproval ? 'Submit application' : 'Register';
        dialog.returnValue = '';
        return new Promise(resolve => {
            dialog.addEventListener('close', () => resolve(dialog.returnValue === 'submit'
                ? Array.from(fields.querySelectorAll('textarea'), input => input.value) : null), { once: true });
            dialog.showModal();
        });
    }

    async function register(id, button) {
        if (!token) {
            showAuth('login');
            return;
        }
        const accountToken = token;
        button.disabled = true;
        try {
            const policy = await request(`/hackathons/${id}/registration-form`);
            const answers = await collectRegistrationAnswers(policy);
            if (answers === null || token !== accountToken) return;
            const result = await request(`/hackathons/${id}/register`, {
                method: 'POST', body: JSON.stringify({ answers, questions: policy.questions })
            });
            if (token !== accountToken) return;
            if (result.waitlisted || result.pending) {
                toast(result.message);
                return;
            }
            await openPasses(result.created ? result : null);
        } catch (error) {
            toast(error.message);
        } finally {
            button.disabled = false;
        }
    }

    return { register, openPasses };
})();

function registerForHackathon(id, button) { return participation.register(id, button); }
function openPasses() { return participation.openPasses(); }
