const resultParams = new URLSearchParams(location.search);
const getElement = id => document.getElementById(id);

function readId(name) {
    const value = resultParams.get(name);
    if (!value || !/^[1-9]\d{0,9}$/.test(value)) return null;
    const id = Number(value);
    return id <= 2147483647 ? id : null;
}

async function getEventData(eventId, resource = '') {
    const response = await fetch(`/api/hackathons/${eventId}${resource}`);
    if (!response.ok) throw new Error('Results are unavailable.');
    return response.json();
}

function renderCertificate(member, event, team, project, endDate, teamUrl) {
    document.title = `${member.name} · Certificate | HackForge`;
    getElement('certificateMember').textContent = member.name;
    getElement('certificateAchievement').textContent =
        `Participated in ${event.title} with ${team.name} and submitted ${project.title}.`;
    getElement('certificateDate').textContent = new Intl.DateTimeFormat(undefined, {
        dateStyle: 'long', timeZone: 'UTC'
    }).format(endDate);
    const verify = getElement('certificateVerify');
    verify.href = location.href;
    verify.textContent = location.href;
    getElement('certificateBack').href = teamUrl.href;
    getElement('certificatePrint').addEventListener('click', () => window.print());
    getElement('certificate').hidden = false;
}

async function renderCertificateSponsors(eventId) {
    const [hub, prizes] = await Promise.all([
        getEventData(eventId, '/hub').catch(() => null),
        getEventData(eventId, '/sponsor-prizes').catch(() => [])
    ]);
    const configuredNames = (hub?.options?.sponsors || '').split(/\r?\n/);
    const sponsors = new Map();
    for (const value of [...configuredNames, ...prizes.map(prize => prize.sponsor)]) {
        const name = value?.trim();
        if (name && !sponsors.has(name.toLowerCase())) sponsors.set(name.toLowerCase(), name);
    }
    const names = getElement('certificateSponsorNames');
    names.replaceChildren(...Array.from(sponsors.values(), name => {
        const item = document.createElement('li');
        item.textContent = name;
        return item;
    }));
    getElement('certificateSponsors').hidden = !names.children.length;
}

function renderTeam(event, team, project, result, rank, teamUrl) {
    document.title = `${team.name} · Results | HackForge`;
    getElement('eventName').textContent = event.title;
    getElement('teamName').textContent = team.name;
    getElement('projectName').textContent = project.title;
    getElement('projectSummary').textContent = project.description;
    getElement('teamRank').textContent = '#' + rank;
    getElement('teamScore').textContent = Number(result.score).toFixed(2) + '%';
    getElement('teamEvaluations').textContent = String(result.judges);

    const qr = qrcode(0, 'M');
    qr.addData(teamUrl.href);
    qr.make();
    const imageUrl = qr.createDataURL(6, 24);
    getElement('teamQr').src = imageUrl;
    const download = getElement('downloadTeamQr');
    download.href = imageUrl;
    download.download = `hackforge-team-${team.id}-qr.gif`;

    const links = getElement('certificateLinks');
    for (const member of team.members) {
        const certificateUrl = new URL(teamUrl);
        certificateUrl.searchParams.set('member', member.id);
        const row = document.createElement('li');
        const link = document.createElement('a');
        link.href = certificateUrl.href;
        link.className = 'button outline';
        link.textContent = member.name;
        row.append(link);
        links.append(row);
    }
    getElement('teamResult').hidden = false;
}

async function showResults() {
    const eventId = readId('event');
    const projectId = readId('project');
    const memberId = readId('member');
    const status = getElement('resultStatus');
    if (!eventId || !projectId || (resultParams.has('member') && !memberId)) {
        status.textContent = 'This HackForge results link is invalid.';
        return;
    }

    try {
        const event = await getEventData(eventId);
        const finish = /(?:Z|[+-]\d{2}:\d{2})$/i.test(event.endDate) ? event.endDate : event.endDate + 'Z';
        const endDate = new Date(finish);
        getElement('eventRankings').href = `/?event=${eventId}#leaderboard`;
        if (!Number.isFinite(endDate.getTime()) || endDate.getTime() > Date.now()) {
            status.textContent = 'Team results and certificates become available after the hackathon ends.';
            return;
        }
        const [teams, projects, standings] = await Promise.all([
            getEventData(eventId, '/teams'), getEventData(eventId, '/projects'), getEventData(eventId, '/leaderboard')
        ]);
        const project = projects.find(row => row.id === projectId && row.status === 'Submitted');
        const result = standings.find(row => row.id === projectId && row.judges > 0);
        // Legacy responses omit the team ID. Match the team name and the full roster in that case.
        const team = result && teams.find(row => result.teamId ? row.id === result.teamId :
            row.name === result.team && row.members.length === result.members.length &&
            row.members.every(member => result.members.includes(member.id)));
        if (!project || !result || !team) {
            status.textContent = 'No published scores or certificates were found for this team.';
            return;
        }
        const teamUrl = new URL('/team-results.html', location.origin);
        teamUrl.searchParams.set('event', eventId);
        teamUrl.searchParams.set('project', projectId);
        const rank = 1 + standings.filter(row => row.judges > 0 && row.score > result.score).length;
        if (memberId) {
            const member = team.members.find(row => row.id === memberId);
            if (!member) {
                status.textContent = 'This participant has no certificate for the selected team.';
                return;
            }
            renderCertificate(member, event, team, project, endDate, teamUrl);
            await renderCertificateSponsors(eventId);
        } else {
            renderTeam(event, team, project, result, rank, teamUrl);
        }
        status.hidden = true;
    } catch {
        status.textContent = 'Could not load team results. Reload the page to try again.';
    }
}

showResults();
