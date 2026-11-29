const byId = id => document.getElementById(id);
const hubStatus = byId('hubStatus');
let projects = [];

function dateText(value) {
    if (!value) return '';
    const utc = /(?:Z|[+-]\d{2}:\d{2})$/i.test(value) ? value : value + 'Z';
    const date = new Date(utc);
    return Number.isFinite(date.getTime())
        ? new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' }).format(date)
        : '';
}

function node(tag, text) {
    const element = document.createElement(tag);
    if (text !== undefined) element.textContent = text;
    return element;
}

function httpLink(label, value) {
    try {
        const url = new URL(value);
        if (!['https:', 'http:'].includes(url.protocol)) return null;
        const link = node('a', label);
        link.href = url.href;
        link.target = '_blank';
        link.rel = 'noopener noreferrer';
        return link;
    } catch {
        return null;
    }
}

function showGallery() {
    const query = byId('hubSearch').value.trim().toLowerCase();
    const visible = projects.filter(project => [project.title, project.team, project.description]
        .some(value => value?.toLowerCase().includes(query)));
    byId('galleryStatus').textContent = !projects.length ? 'No projects submitted yet.'
        : `${visible.length} of ${projects.length} projects`;
    byId('hubProjects').replaceChildren(...visible.map(project => {
        const card = node('article');
        card.className = 'project-card';
        card.append(node('h3', project.title), node('p', project.team), node('p', project.description));
        const links = node('div');
        links.className = 'hub-actions';
        for (const [label, value] of [['Demo', project.demoUrl], ['Repository', project.repositoryUrl], ['Video', project.videoUrl], ['Screenshot', project.screenshotUrl]]) {
            const link = httpLink(label, value);
            if (link) links.append(link);
        }
        card.append(links);
        return card;
    }));
}

async function load() {
    const id = new URLSearchParams(location.search).get('id');
    if (!id || !/^[1-9]\d{0,9}$/.test(id)) {
        hubStatus.textContent = 'This event link is invalid.';
        return;
    }
    try {
        const response = await fetch(`/api/hackathons/${id}/hub`);
        if (!response.ok) throw new Error('This hackathon is unavailable.');
        const { hackathon, options, announcements } = await response.json();
        document.title = hackathon.title + ' | HackForge';
        byId('hubCategory').textContent = hackathon.category;
        byId('hubTitle').textContent = hackathon.title;
        byId('hubDescription').textContent = hackathon.description;
        byId('hubRankings').href = `/?event=${id}#leaderboard`;
        for (const [label, value] of [
            ['Format', options?.mode], ['Location', hackathon.location],
            ['Starts', dateText(hackathon.startDate)], ['Ends', dateText(hackathon.endDate)],
            ['Registration deadline', dateText(hackathon.registrationDeadline)],
            ['Submission deadline', dateText(options?.submissionDeadline)],
            ['Registration capacity', options?.registrationCapacity], ['Maximum team size', options?.teamSizeLimit]
        ]) {
            if (value) byId('hubFacts').append(node('dt', label), node('dd', value));
        }
        const sections = byId('hubSections');
        for (const [label, key] of [
            ['Schedule', 'schedule'], ['Tracks', 'tracks'], ['Rules', 'rules'],
            ['Prizes', 'prizes'], ['FAQ', 'faq'], ['Sponsors', 'sponsors']
        ]) {
            if (!options?.[key]) continue;
            const section = node('section');
            section.append(node('h2', label), node('p', options[key]));
            sections.append(section);
        }
        if (announcements.length) {
            const section = node('section');
            section.append(node('h2', 'Announcements'));
            for (const item of announcements) {
                section.append(node('h3', item.title), node('p', item.content));
            }
            sections.append(section);
        }
        hubStatus.hidden = true;
        byId('hubContent').hidden = false;
        loadTeamDirectory(id);
        loadSponsorPrizeList(id);
        loadEventQuestions(id);
        const gallery = await fetch(`/api/hackathons/${id}/projects`);
        if (!gallery.ok) throw new Error('Could not load projects.');
        projects = await gallery.json();
        showGallery();
        byId('hubSearch').addEventListener('input', showGallery);
    } catch (error) {
        const status = byId('hubContent').hidden ? hubStatus : byId('galleryStatus');
        status.textContent = error.message;
    }
}

load();

async function loadTeamDirectory(eventId) {
    const status = byId('teamDirectoryStatus');
    try {
        const result = await fetch('/api/hackathons/' + encodeURIComponent(eventId) + '/teams');
        if (!result.ok) throw new Error('Could not load teams.');
        const teams = await result.json();
        const token = localStorage.getItem('hf_token');
        const list = byId('teamDirectory');
        status.textContent = teams.length ? '' : 'No teams yet.';
        for (const team of teams) {
            const row = node('li');
            row.append(node('strong', team.name), node('span', ' · ' + team.members.length + ' members '));
            if (token) {
                const ask = node('button', 'Request to join');
                ask.className = 'outline';
                ask.onclick = async () => {
                    ask.disabled = true;
                    try {
                        const response = await fetch('/api/teams/' + team.id + '/join-requests', {
                            method: 'POST', headers: { Authorization: 'Bearer ' + token }
                        });
                        const data = await response.json().catch(() => ({}));
                        if (!response.ok) throw new Error(data.message || 'Sign in as a participant to request to join.');
                        status.textContent = 'Request sent to ' + team.name + '.';
                    } catch (error) {
                        status.textContent = error.message;
                        ask.disabled = false;
                    }
                };
                row.append(ask);
            }
            list.append(row);
        }
    } catch (error) {
        status.textContent = error.message;
    }
}

async function loadSponsorPrizeList(eventId) {
    const section = byId('publicSponsorPrizes');
    try {
        const response = await fetch('/api/hackathons/' + encodeURIComponent(eventId) + '/sponsor-prizes');
        if (!response.ok) return;
        const prizes = await response.json();
        if (!prizes.length) return;
        const list = section.querySelector('ul');
        for (const prize of prizes) {
            const row = node('li');
            row.append(node('h3', prize.name), node('p', prize.challenge));
            if (prize.sponsor) row.append(node('p', 'Sponsored by ' + prize.sponsor));
            if (prize.winner) row.append(node('strong', 'Winner: ' + prize.winner));
            list.append(row);
        }
        section.hidden = false;
    } catch {
        // The event and gallery remain usable if the prize list is temporarily unavailable.
    }
}

async function loadEventQuestions(eventId, before = null) {
    const token = localStorage.getItem('hf_token');
    if (!token) return;
    const path = '/api/hackathons/' + encodeURIComponent(eventId) + '/questions';
    const section = byId('eventQuestions');
    const status = byId('questionsStatus');
    const form = byId('askQuestionForm');

    async function send(suffix = '', method = 'GET', body) {
        const response = await fetch(path + suffix, {
            method, headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json' },
            body: body === undefined ? undefined : JSON.stringify(body)
        });
        if (!response.ok) throw Error('Could not complete the request (' + response.status + ').');
        return response.status === 204 ? null : response.json();
    }

    try {
        const data = await send(before ? '?before=' + encodeURIComponent(before) : '');
        section.hidden = false;
        status.textContent = data.items.length ? '' : 'No questions yet.';
        const list = byId('questionList');
        list.replaceChildren();
        for (const item of data.items) {
            const row = node('li');
            row.append(node('h3', item.question), node('p', item.answer || 'Awaiting a staff answer.'));
            if (data.canAnswer) {
                const answerForm = node('form');
                const label = node('label', 'Staff answer');
                const input = node('textarea');
                input.required = true;
                input.maxLength = 1500;
                input.value = item.answer;
                label.append(input);
                const button = node('button', 'Save answer');
                answerForm.append(label, button);
                answerForm.onsubmit = async event => {
                    event.preventDefault();
                    button.disabled = true;
                    try {
                        await send('/' + item.id + '/answer', 'PUT', { answer: input.value });
                        await loadEventQuestions(eventId, before);
                    } catch (error) {
                        status.textContent = error.message;
                    } finally {
                        button.disabled = false;
                    }
                };
                row.append(answerForm);
            }
            if (item.canRemove) {
                const remove = node('button', 'Remove question');
                remove.className = 'outline';
                remove.onclick = async () => {
                    if (!confirm('Remove this question from the event?')) return;
                    try {
                        await send('/' + item.id, 'DELETE');
                        await loadEventQuestions(eventId, before);
                    } catch (error) {
                        status.textContent = error.message;
                    }
                };
                row.append(remove);
            }
            list.append(row);
        }
        const older = byId('moreQuestions');
        older.hidden = !data.next;
        older.onclick = () => loadEventQuestions(eventId, data.next);
        byId('latestQuestions').onclick = () => loadEventQuestions(eventId);
        form.onsubmit = async event => {
            event.preventDefault();
            const button = form.querySelector('button');
            button.disabled = true;
            try {
                await send('', 'POST', { question: form.elements.question.value });
                form.reset();
                await loadEventQuestions(eventId);
            } catch (error) {
                status.textContent = error.message;
            } finally {
                button.disabled = false;
            }
        };
    } catch (error) {
        if (!section.hidden) status.textContent = error.message;
    }
}
