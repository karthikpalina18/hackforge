const byId = id => document.getElementById(id);
const token = localStorage.getItem('hf_token');
const staffStatus = byId('staffStatus');
const checkInPanel = byId('checkInPanel');
const checkInEvent = byId('checkInEvent');
const checkInCode = byId('checkInCode');
const checkInSubmit = byId('checkInSubmit');
const checkInStatus = byId('checkInStatus');
const camera = byId('checkInCamera');
const scanButton = byId('scanPass');
const volunteerPanel = byId('volunteerPanel');
const volunteerStatus = byId('volunteerStatus');
let eventRows = [];
let cameraSession = 0;
let stream;

async function request(path, method = 'GET', body) {
    const response = await fetch('/api' + path, {
        method, headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json' },
        body: body === undefined ? undefined : JSON.stringify(body)
    });
    const data = await response.json().catch(() => null);
    if (!response.ok) {
        const message = response.status === 401 ? 'Sign in again on the HackForge home page.'
            : response.status === 403 ? 'This account does not have access to that action.'
            : data?.message || `Request failed (${response.status}).`;
        throw Object.assign(new Error(message), { status: response.status });
    }
    return data;
}

function selectedEvent() {
    return eventRows.find(row => String(row.id) === checkInEvent.value);
}

function updateSummary() {
    const event = selectedEvent();
    byId('checkInSummary').textContent = event
        ? `${event.checkedIn} checked in · ${event.registered} registered` : 'No check-in events assigned.';
}

async function loadEvents() {
    const selected = checkInEvent.value;
    eventRows = await request('/check-in/events');
    checkInEvent.replaceChildren(...eventRows.map(row => new Option(row.title, row.id)));
    if (eventRows.some(row => String(row.id) === selected)) checkInEvent.value = selected;
    checkInPanel.hidden = !eventRows.length;
    updateSummary();
}

async function loadVolunteers() {
    const event = selectedEvent();
    const list = byId('volunteerList');
    list.replaceChildren();
    volunteerPanel.hidden = !event?.canManage;
    if (!event?.canManage) return;
    volunteerStatus.textContent = 'Loading volunteers…';
    try {
        const volunteers = await request(`/staff/events/${event.id}/volunteers`);
        if (selectedEvent()?.id !== event.id) return;
        volunteerStatus.textContent = volunteers.length ? '' : 'No volunteers assigned.';
        for (const volunteer of volunteers) {
            const row = document.createElement('li');
            row.textContent = `${volunteer.fullName} (${volunteer.email})`;
            const remove = document.createElement('button');
            remove.className = 'outline';
            remove.textContent = 'Remove';
            remove.addEventListener('click', async () => {
                remove.disabled = true;
                try {
                    await request(`/staff/events/${event.id}/volunteers/${volunteer.id}`, 'DELETE');
                    await loadVolunteers();
                } catch (error) {
                    volunteerStatus.textContent = error.message;
                    remove.disabled = false;
                }
            });
            row.append(remove);
            list.append(row);
        }
    } catch (error) {
        if (selectedEvent()?.id === event.id) volunteerStatus.textContent = error.message;
    }
}

const eventDetailsForm = byId('eventDetailsForm');
const eventDetailsStatus = byId('eventDetailsStatus');
let eventDetailsRequest = 0;

async function loadManageEvent() {
    const sequence = ++eventDetailsRequest;
    const event = selectedEvent();
    const panel = byId('manageEvent');
    byId('assignJudgeForm').hidden = !event?.canDelegate;
    loadCoOrganizers(event);
    loadSponsorPrizes(event);
    loadRegistrationForm(event);
    panel.hidden = !event?.canManage;
    if (panel.hidden) return;
    eventDetailsForm.reset();
    eventDetailsForm.querySelector('button').disabled = true;
    eventDetailsStatus.textContent = 'Loading event details…';
    byId('eventReport').textContent = '';
    byId('viewEventPage').href = `/event.html?id=${event.id}`;
    try {
        const [data, stats] = await Promise.all([
            request(`/hackathons/${event.id}/hub`),
            request(`/hackathons/${event.id}/organizer-summary`)
        ]);
        if (sequence !== eventDetailsRequest) return;
        const values = data.options || {};
        for (const key of ['mode','schedule','tracks','rules','prizes','faq','sponsors','registrationCapacity','teamSizeLimit']) {
            eventDetailsForm.elements[key].value = values[key] ?? (key === 'mode' ? 'Online' : '');
        }
        if (values.submissionDeadline) {
            const raw = values.submissionDeadline;
            const utc = /(?:Z|[+-]\d{2}:\d{2})$/i.test(raw) ? raw : raw + 'Z';
            const date = new Date(utc);
            date.setMinutes(date.getMinutes() - date.getTimezoneOffset());
            if (Number.isFinite(date.getTime())) eventDetailsForm.elements.submissionDeadline.value = date.toISOString().slice(0,16);
        }
        eventDetailsForm.elements.allowLateSubmissions.checked = Boolean(values.allowLateSubmissions);
        byId('eventReport').textContent = `${stats.registrations} registered · ${stats.checkedIn} checked in · ${stats.waitlisted} waiting · ${stats.teams} teams · ${stats.submissions} submissions`;
        eventDetailsStatus.textContent = '';
        eventDetailsForm.querySelector('button').disabled = false;
    } catch (error) {
        if (sequence === eventDetailsRequest) eventDetailsStatus.textContent = error.message;
    }
}

eventDetailsForm.addEventListener('submit', async event => {
    event.preventDefault();
    const selected = selectedEvent();
    if (!selected?.canManage) return;
    const button = eventDetailsForm.querySelector('button');
    const payload = Object.fromEntries(new FormData(eventDetailsForm));
    for (const key of ['registrationCapacity','teamSizeLimit']) payload[key] = payload[key] ? Number(payload[key]) : null;
    payload.submissionDeadline = payload.submissionDeadline ? new Date(payload.submissionDeadline).toISOString() : null;
    payload.allowLateSubmissions = eventDetailsForm.elements.allowLateSubmissions.checked;
    button.disabled = true;
    try {
        await request(`/hackathons/${selected.id}/hub`, 'PUT', payload);
        if (selectedEvent()?.id === selected.id) eventDetailsStatus.textContent = 'Saved to the public event page.';
    } catch (error) {
        if (selectedEvent()?.id === selected.id) eventDetailsStatus.textContent = error.message;
    } finally {
        if (selectedEvent()?.id === selected.id) button.disabled = false;
    }
});

byId('eventAnnouncementForm').addEventListener('submit', async event => {
    event.preventDefault();
    const selected = selectedEvent();
    if (!selected?.canManage) return;
    const form = event.currentTarget;
    const button = form.querySelector('button');
    button.disabled = true;
    try {
        await request(`/hackathons/${selected.id}/announcements`, 'POST', Object.fromEntries(new FormData(form)));
        if (selectedEvent()?.id === selected.id) {
            byId('announcementStatus').textContent = 'Published on the event page.';
            form.reset();
        }
    } catch (error) {
        if (selectedEvent()?.id === selected.id) byId('announcementStatus').textContent = error.message;
    } finally {
        button.disabled = false;
    }
});

byId('exportAttendance').addEventListener('click', async event => {
    const selected = selectedEvent();
    if (!selected?.canManage) return;
    const button = event.currentTarget;
    button.disabled = true;
    try {
        const response = await fetch(`/api/hackathons/${selected.id}/attendance.csv`, { headers: { Authorization: 'Bearer ' + token } });
        if (!response.ok) throw new Error('Could not download attendance.');
        const url = URL.createObjectURL(await response.blob());
        const link = document.createElement('a');
        link.href = url;
        link.download = `hackforge-event-${selected.id}-attendance.csv`;
        link.click();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (error) {
        eventDetailsStatus.textContent = error.message;
    } finally {
        button.disabled = false;
    }
});
async function loadJudgingAdmin() {
    const event = selectedEvent();
    const panel = byId('judgingAdminPanel');
    const status = byId('rubricStatus');
    const list = byId('rubricList');
    panel.hidden = !event?.canManage;
    list.replaceChildren();
    status.textContent = '';
    byId('assignJudgeStatus').textContent = '';
    if (panel.hidden) return;
    try {
        const criteria = await request(`/hackathons/${event.id}/criteria`);
        if (selectedEvent()?.id !== event.id) return;
        for (const item of criteria) {
            const row = document.createElement('li');
            row.textContent = `${item.name} · ${item.maxScore} marks · ${(item.weight * 100).toLocaleString()}%`;
            list.append(row);
        }
        const weight = criteria.reduce((total, criterion) => total + criterion.weight, 0);
        status.textContent = criteria.length
            ? `Current total weight: ${(weight * 100).toLocaleString()}%`
            : 'Add the scoring criteria before judging starts.';
    } catch (error) {
        if (selectedEvent()?.id === event.id) status.textContent = error.message;
    }
}

byId('assignJudgeForm').addEventListener('submit', async event => {
    event.preventDefault();
    const selected = selectedEvent();
    if (!selected?.canManage) return;
    const form = event.currentTarget;
    const button = form.querySelector('button');
    const status = byId('assignJudgeStatus');
    button.disabled = true;
    try {
        await request(`/hackathons/${selected.id}/judges`, 'POST', { email: form.elements.email.value.trim() });
        form.reset();
        status.textContent = 'Judge assigned. They can sign in again to open Judge workspace.';
    } catch (error) {
        status.textContent = error.message;
    } finally {
        button.disabled = false;
    }
});

byId('addCriterionForm').addEventListener('submit', async event => {
    event.preventDefault();
    const selected = selectedEvent();
    if (!selected?.canManage) return;
    const form = event.currentTarget;
    const button = form.querySelector('button');
    const status = byId('rubricStatus');
    button.disabled = true;
    try {
        await request(`/hackathons/${selected.id}/criteria`, 'POST', {
            name: form.elements.name.value.trim(), maxScore: Number(form.elements.maxScore.value),
            weight: Number(form.elements.weight.value) / 100
        });
        form.reset();
        await loadJudgingAdmin();
        status.textContent = 'Scoring criterion added.';
    } catch (error) {
        status.textContent = error.message;
    } finally {
        button.disabled = false;
    }
});
byId('volunteerForm').addEventListener('submit', async event => {
    event.preventDefault();
    const hackathon = selectedEvent();
    if (!hackathon?.canManage) return;
    const form = event.currentTarget;
    const button = form.querySelector('button');
    button.disabled = true;
    try {
        await request(`/staff/events/${hackathon.id}/volunteers`, 'POST', { email: form.elements.email.value.trim() });
        form.reset();
        await loadVolunteers();
        await loadJudgingAdmin();
    } catch (error) {
        volunteerStatus.textContent = error.message;
    } finally {
        button.disabled = false;
    }
});

byId('createEventForm').addEventListener('submit', async event => {
    event.preventDefault();
    const form = event.currentTarget;
    const data = Object.fromEntries(new FormData(form));
    const status = byId('createStatus');
    if (data.registrationDeadline > data.startDate || data.endDate <= data.startDate) {
        status.textContent = 'Use a deadline on or before the start and an end date after the start.';
        return;
    }
    for (const key of ['registrationDeadline', 'startDate', 'endDate']) data[key] = new Date(data[key]).toISOString();
    const button = form.querySelector('button');
    button.disabled = true;
    try {
        const created = await request('/hackathons', 'POST', data);
        form.reset();
        status.textContent = 'Hackathon created.';
        await loadEvents();
        checkInEvent.value = String(created.id);
        updateSummary();
        await loadManageEvent();
        await loadVolunteers();
        await loadJudgingAdmin();
    } catch (error) {
        status.textContent = error.message;
    } finally {
        button.disabled = false;
    }
});

byId('checkInForm').addEventListener('submit', async event => {
    event.preventDefault();
    const hackathon = selectedEvent();
    if (!hackathon || checkInSubmit.disabled) return;
    stopCamera();
    checkInSubmit.disabled = scanButton.disabled = checkInEvent.disabled = true;
    checkInStatus.textContent = 'Checking pass…';
    try {
        const result = await request(`/hackathons/${hackathon.id}/check-in`, 'POST', { code: checkInCode.value.trim() });
        checkInStatus.textContent = result.alreadyCheckedIn
            ? `${result.name} was already checked in.` : `${result.name} checked in.`;
        checkInCode.value = '';
        if (!result.alreadyCheckedIn) hackathon.checkedIn++;
        updateSummary();
    } catch (error) {
        checkInStatus.textContent = error.message;
    } finally {
        checkInSubmit.disabled = scanButton.disabled = checkInEvent.disabled = false;
    }
});

checkInEvent.addEventListener('change', () => {
    stopCamera();
    checkInCode.value = '';
    checkInStatus.textContent = '';
    updateSummary();
    loadVolunteers();
    loadJudgingAdmin();
    loadManageEvent();
});
scanButton.addEventListener('click', toggleCamera);
window.addEventListener('pagehide', stopCamera);

let scorecardRequest = 0;

async function loadScorecards() {
    const sequence = ++scorecardRequest;
    const eventId = byId('judgeEvent').value;
    const container = byId('judgeScorecards');
    const status = byId('judgeStatus');
    container.replaceChildren();
    if (!eventId) {
        status.textContent = 'No hackathons assigned.';
        return;
    }
    status.textContent = 'Loading team scorecards…';
    try {
        const data = await request(`/staff/judge/events/${eventId}/scorecards`);
        if (sequence !== scorecardRequest) return;
        status.textContent = !data.criteria.length ? 'The organizer has not added a scoring rubric yet.'
            : !data.teams.length ? 'No teams are registered for this hackathon.'
            : `${data.teams.filter(team => team.review).length} of ${data.teams.length} teams scored by you.`;
        if (data.criteria.length) {
            for (const team of data.teams) container.append(createScorecard(eventId, team, data.criteria));
        }
    } catch (error) {
        if (sequence === scorecardRequest) {
            status.textContent = error.status === 404
                ? 'The running server does not have the scoring update yet. Restart HackForge and reload this page.'
                : error.message;
            const retry = document.createElement('button');
            retry.type = 'button';
            retry.className = 'outline';
            retry.textContent = 'Reload scorecards';
            retry.addEventListener('click', loadScorecards);
            container.append(retry);
        }
    }
}

function createScorecard(eventId, team, criteria) {
    const card = document.createElement('details');
    const heading = document.createElement('summary');
    heading.textContent = team.name + (team.review ? ' · Scored' : '');
    card.append(heading);

    const project = document.createElement('p');
    project.textContent = team.status === 'Draft' ? 'A draft is waiting for the team to submit it.'
        : team.project || 'Evaluate the team’s live presentation.';
    card.append(project);
    if (team.status === 'Draft') return card;

    const form = document.createElement('form');
    const scoreInputs = new Map();
    for (const criterion of criteria) {
        const label = document.createElement('label');
        label.textContent = `${criterion.name} · out of ${criterion.maxScore} · weight ${Number(criterion.weight * 100).toLocaleString()}%`;
        const score = document.createElement('input');
        score.type = 'number';
        score.min = 0;
        score.max = criterion.maxScore;
        score.step = '0.01';
        score.required = true;
        score.value = team.review?.scores[criterion.id] ?? '';
        scoreInputs.set(criterion.id, score);
        label.append(score);
        form.append(label);
    }
    const feedbackLabel = document.createElement('label');
    feedbackLabel.textContent = 'Optional feedback';
    const feedback = document.createElement('textarea');
    feedback.maxLength = 2000;
    feedback.value = team.review?.feedback ?? '';
    feedbackLabel.append(feedback);

    const save = document.createElement('button');
    save.textContent = 'Save scores';
    const status = document.createElement('p');
    status.setAttribute('role', 'status');
    form.append(feedbackLabel, save, status);
    card.append(form);

    form.addEventListener('submit', async event => {
        event.preventDefault();
        save.disabled = true;
        try {
            const scores = Object.fromEntries([...scoreInputs].map(([id, input]) => [id, input.valueAsNumber]));
            const saved = await request(`/staff/judge/events/${eventId}/scorecards/${team.id}`, 'PUT', {
                scores, feedback: feedback.value
            });
            const max = criteria.reduce((sum, c) => sum + c.maxScore * c.weight, 0);
            status.textContent = `Saved. Your weighted score is ${saved.weightedScore.toFixed(2)} out of ${Number(max.toFixed(2))}.`;
            heading.textContent = team.name + ' · Scored';
            if (!team.review && byId('judgeEvent').value === eventId) {
                team.review = { scores };
                const cards = byId('judgeScorecards').querySelectorAll('summary');
                const count = [...cards].filter(summary => summary.textContent.endsWith(' · Scored')).length;
                byId('judgeStatus').textContent = `${count} of ${cards.length} teams scored by you.`;
            }
        } catch (error) {
            status.textContent = error.message;
        } finally {
            save.disabled = false;
        }
    });
    return card;
}
async function loadStaff() {
    if (!token) {
        staffStatus.textContent = 'Sign in on the HackForge home page to open your staff workspace.';
        return;
    }
    staffStatus.textContent = 'Loading workspace…';
    try {
        const user = await request('/users/me');
        const canManage = ['Organizer', 'Administrator'].includes(user.role);
        if (user.role === 'Administrator') { showAuditPanel(); loadAdminAccounts(); }
        byId('staffTitle').textContent = canManage ? 'Admin panel' : user.role === 'Judge' ? 'Judge workspace' : 'Volunteer check-in';
        byId('staffAccount').textContent = `${user.name} · ${user.role}`;
        byId('createEvent').hidden = !canManage;
        if (canManage && location.hash === '#createEvent') byId('createEvent').scrollIntoView();
        if (user.role === 'Judge') {
            byId('judgePanel').hidden = false;
            const events = await request('/staff/judge/events');
            const select = byId('judgeEvent');
            select.replaceChildren(...events.map(event => new Option(event.title, event.id)));
            select.disabled = events.length === 0;
            select.addEventListener('change', loadScorecards);
            loadScorecards();
        }
        await loadEvents();
        await loadVolunteers();
        await loadJudgingAdmin();
        await loadManageEvent();
        staffStatus.textContent = !eventRows.length && !canManage && user.role !== 'Judge'
            ? 'Ask your organizer to assign this account to a hackathon’s check-in team.' : '';
    } catch (error) {
        staffStatus.textContent = error.message;
    }
}

loadStaff();
    function stopCamera() {
        cameraSession++;
        stream?.getTracks().forEach(track => track.stop());
        stream = null;
        camera.srcObject = null;
        camera.hidden = true;
        scanButton.textContent = 'Scan QR';
    }

    async function toggleCamera() {
        if (scanButton.textContent === 'Stop camera') {
            stopCamera();
            return;
        }
        if (!navigator.mediaDevices?.getUserMedia || typeof jsQR !== 'function') {
            checkInStatus.textContent = 'Camera scanning is unavailable here. Paste the pass code instead.';
            return;
        }
        const session = ++cameraSession;
        scanButton.textContent = 'Stop camera';
        checkInStatus.textContent = 'Point the camera at the attendee QR pass.';
        try {
            const capture = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' }, audio: false });
            if (session !== cameraSession || checkInPanel.hidden) {
                capture.getTracks().forEach(track => track.stop());
                return;
            }
            stream = capture;
            camera.srcObject = stream;
            camera.hidden = false;
            const canvas = document.createElement('canvas');
            const context = canvas.getContext('2d', { willReadFrequently: true });
            const scanFrame = () => {
                if (session !== cameraSession || checkInPanel.hidden) return;
                if (camera.readyState >= 2 && camera.videoWidth) {
                    const scale = Math.min(1, 640 / Math.max(camera.videoWidth, camera.videoHeight));
                    canvas.width = Math.round(camera.videoWidth * scale);
                    canvas.height = Math.round(camera.videoHeight * scale);
                    context.drawImage(camera, 0, 0, canvas.width, canvas.height);
                    const frame = context.getImageData(0, 0, canvas.width, canvas.height);
                    const code = jsQR(frame.data, frame.width, frame.height, { inversionAttempts: 'dontInvert' })?.data;
                    if (code && /^[0-9a-f]{32}$/i.test(code)) {
                        checkInCode.value = code;
                        stopCamera();
                        checkInStatus.textContent = 'Pass scanned. Select Check in to confirm.';
                        checkInSubmit.focus();
                        return;
                    }
                }
                setTimeout(scanFrame, 150);
            };
            scanFrame();
        } catch {
            if (session !== cameraSession) return;
            stopCamera();
            checkInStatus.textContent = 'Could not open the camera. Paste the pass code instead.';
        }
    }

async function loadAudit(before = null) {
    const status = byId('auditStatus');
    const older = byId('auditOlder');
    const refresh = byId('auditRefresh');
    older.disabled = refresh.disabled = true;
    status.textContent = 'Loading audit log…';
    try {
        const data = await request('/admin/audit' + (before ? '?before=' + encodeURIComponent(before) : ''));
        byId('auditEntries').replaceChildren(...data.entries.map(entry => {
            const row = document.createElement('li');
            const date = new Date(entry.occurredAt.endsWith('Z') ? entry.occurredAt : entry.occurredAt + 'Z');
            row.textContent = `${date.toLocaleString()} · Account ${entry.actorId} · ${entry.action}`;
            return row;
        }));
        status.textContent = data.entries.length ? '' : 'No actions recorded yet.';
        older.hidden = !data.next;
        older.onclick = () => loadAudit(data.next);
    } catch (error) {
        status.textContent = error.message;
    } finally {
        older.disabled = refresh.disabled = false;
    }
}

function showAuditPanel() {
    byId('auditPanel').hidden = false;
    byId('auditRefresh').onclick = () => loadAudit();
    loadAudit();
}

async function loadCoOrganizers(event) {
    const panel = byId('coOrganizerPanel');
    panel.hidden = !event?.canDelegate;
    if (panel.hidden) return;
    const status = byId('coOrganizerStatus');
    const list = byId('coOrganizerList');
    const form = byId('coOrganizerForm');
    const path = '/hackathons/' + event.id + '/co-organizers';
    list.replaceChildren();
    status.textContent = 'Loading co-organizers…';
    form.onsubmit = async action => {
        action.preventDefault();
        const button = form.querySelector('button');
        button.disabled = true;
        try {
            await request(path, 'POST', { email: form.elements.email.value.trim() });
            form.reset();
            if (selectedEvent()?.id === event.id) await loadCoOrganizers(event);
        } catch (error) {
            status.textContent = error.message;
        } finally {
            button.disabled = false;
        }
    };

    try {
        const people = await request(path);
        if (selectedEvent()?.id !== event.id) return;
        status.textContent = people.length ? '' : 'No co-organizers assigned.';
        for (const person of people) {
            const row = document.createElement('li');
            row.textContent = person.fullName + ' (' + person.email + ') ';
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.className = 'outline';
            remove.textContent = 'Remove';
            remove.onclick = async () => {
                remove.disabled = true;
                try {
                    await request(path + '/' + person.id, 'DELETE');
                    if (selectedEvent()?.id === event.id) await loadCoOrganizers(event);
                } catch (error) {
                    status.textContent = error.message;
                    remove.disabled = false;
                }
            };
            row.append(remove);
            list.append(row);
        }
    } catch (error) {
        if (selectedEvent()?.id === event.id) status.textContent = error.message;
    }
}

async function loadSponsorPrizes(event) {
    const panel = byId('sponsorPrizePanel');
    panel.hidden = !event?.canManage;
    if (panel.hidden) return;
    const status = byId('sponsorPrizeStatus');
    const list = byId('sponsorPrizeList');
    const form = byId('sponsorPrizeForm');
    const path = '/hackathons/' + event.id + '/sponsor-prizes';
    list.replaceChildren();
    status.textContent = 'Loading sponsor prizes…';
    form.onsubmit = async action => {
        action.preventDefault();
        const submit = form.querySelector('button');
        submit.disabled = true;
        try {
            await request(path, 'POST', Object.fromEntries(new FormData(form)));
            if (selectedEvent()?.id === event.id) {
                form.reset();
                await loadSponsorPrizes(event);
            }
        } catch (error) {
            status.textContent = error.message;
        } finally {
            submit.disabled = false;
        }
    };

    try {
        const [prizes, projects, details] = await Promise.all([
            request(path), request('/hackathons/' + event.id + '/projects'), request('/hackathons/' + event.id + '/hub')
        ]);
        if (selectedEvent()?.id !== event.id) return;
        const stamp = details.hackathon.endDate;
        const end = Date.parse(/(?:Z|[+-]\d{2}:\d{2})$/i.test(stamp) ? stamp : stamp + 'Z');
        status.textContent = prizes.length ? '' : 'No sponsor prizes yet.';
        for (const prize of prizes) {
            const row = document.createElement('li');
            row.textContent = prize.name + (prize.winner ? ' · Winner: ' + prize.winner : '');
            if (projects.length && end <= Date.now()) {
                const awardForm = document.createElement('form');
                const label = document.createElement('label');
                label.textContent = 'Winning project';
                const select = document.createElement('select');
                select.append(...projects.map(project => new Option(project.title + ' · ' + project.team, project.id)));
                if (prize.projectId) select.value = String(prize.projectId);
                label.append(select);
                const submit = document.createElement('button');
                submit.textContent = 'Publish winner';
                awardForm.append(label, submit);
                awardForm.onsubmit = async action => {
                    action.preventDefault();
                    submit.disabled = true;
                    try {
                        await request(path + '/' + prize.id + '/winner', 'PUT', { projectId: Number(select.value) });
                        if (selectedEvent()?.id === event.id) await loadSponsorPrizes(event);
                    } catch (error) {
                        status.textContent = error.message;
                        submit.disabled = false;
                    }
                };
                row.append(awardForm);
            }
            list.append(row);
        }
    } catch (error) {
        if (selectedEvent()?.id === event.id) status.textContent = error.message;
    }
}

async function loadRegistrationForm(event, after = 0) {
    const panel = byId('registrationFormPanel');
    panel.hidden = !event?.canManage;
    if (panel.hidden) return;
    const path = '/hackathons/' + event.id;
    const status = byId('registrationFormStatus');
    const list = byId('registrationApplications');
    const form = byId('registrationSettings');
    const more = byId('moreApplications');
    status.textContent = 'Loading registration form…';
    more.hidden = true;

    form.onsubmit = async action => {
        action.preventDefault();
        try {
            await request(path + '/registration-form', 'PUT', {
                questions: form.elements.questions.value, requiresApproval: form.elements.requiresApproval.checked
            });
            if (selectedEvent()?.id === event.id) {
                await loadRegistrationForm(event);
                status.textContent = 'Registration form saved.';
            }
        } catch (error) {
            status.textContent = error.message;
        }
    };

    try {
        const [policy, applications] = await Promise.all([
            request(path + '/registration-form'), request(path + '/applications?after=' + after)
        ]);
        if (selectedEvent()?.id !== event.id) return;
        form.elements.questions.value = policy.questions.join('\n');
        form.elements.requiresApproval.checked = policy.requiresApproval;
        list.replaceChildren();
        status.textContent = applications.rows.length ? '' : 'No applications yet.';
        for (const application of applications.rows) {
            const row = document.createElement('li');
            const name = document.createElement('strong');
            name.textContent = application.fullName + ' · ' + application.status;
            row.append(name);
            for (const answer of application.answers || []) {
                const text = document.createElement('p');
                text.textContent = answer.question + ' — ' + answer.value;
                row.append(text);
            }
            if (application.status === 'Pending') {
                for (const approve of [true, false]) {
                    const button = document.createElement('button');
                    button.type = 'button';
                    button.className = 'outline';
                    button.textContent = approve ? 'Approve and issue ticket' : 'Decline';
                    button.onclick = async () => {
                        button.disabled = true;
                        try {
                            const result = await request(path + '/applications/' + application.userId, 'PUT', { approve });
                            if (selectedEvent()?.id !== event.id) return;
                            await loadRegistrationForm(event, after);
                            status.textContent = result.status === 'Declined' ? 'Application declined.' :
                                result.emailStatus === 'sent' ? 'Approved and ticket emailed.' :
                                    'Approved. The ticket is available in My passes.';
                        } catch (error) {
                            status.textContent = error.message;
                            button.disabled = false;
                        }
                    };
                    row.append(button);
                }
            }
            list.append(row);
        }
        more.hidden = !applications.next;
        more.onclick = () => loadRegistrationForm(event, applications.next);
    } catch (error) {
        if (selectedEvent()?.id === event.id) status.textContent = error.message;
    }
}

async function loadAdminAccounts(after = 0) {
    const panel = byId('adminAccounts');
    panel.hidden = false;
    const status = byId('adminAccountStatus');
    const list = byId('adminAccountList');
    const more = byId('adminAccountMore');
    status.textContent = 'Loading accounts…';
    try {
        const result = await request('/admin/accounts?after=' + after);
        list.replaceChildren();
        for (const account of result.rows) {
            const row = document.createElement('li');
            row.textContent = account.fullName + ' · ' + account.email + ' · ' + account.role;
            if (account.role !== 'Administrator') {
                const form = document.createElement('form');
                const label = document.createElement('label');
                label.textContent = 'Role for ' + account.fullName;
                const select = document.createElement('select');
                select.append(...['Participant', 'Organizer', 'Judge'].map(role => new Option(role, role)));
                select.value = account.role;
                label.append(select);
                const button = document.createElement('button');
                button.textContent = 'Update role';
                form.append(label, button);
                form.onsubmit = async event => {
                    event.preventDefault();
                    button.disabled = true;
                    try {
                        await request('/admin/accounts/' + account.id + '/role', 'PUT', { role: select.value });
                        await loadAdminAccounts(after);
                        status.textContent = 'Role saved.';
                    } catch (error) {
                        status.textContent = error.message;
                    } finally {
                        button.disabled = false;
                    }
                };
                row.append(form);
            }
            list.append(row);
        }
        more.hidden = !result.next;
        more.onclick = () => loadAdminAccounts(result.next);
        byId('adminAccountFirst').onclick = () => loadAdminAccounts();
        status.textContent = result.rows.length ? '' : 'No accounts found.';
    } catch (error) {
        status.textContent = error.message;
    }
}
