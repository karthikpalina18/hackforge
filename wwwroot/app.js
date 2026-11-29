const API='/api';let token=localStorage.getItem('hf_token')||'';let currentUser=JSON.parse(localStorage.getItem('hf_user')||'null');let authMode='login';let hackathons=[];
async function request(path,options={}){const headers={'Content-Type':'application/json',...(options.headers||{})};if(token)headers.Authorization='Bearer '+token;const r=await fetch(API+path,{...options,headers});let data=null;try{data=await r.json()}catch{}if(!r.ok)throw new Error(data?.message||`Request failed (${r.status})`);return data}
function toast(msg){const el=document.getElementById('toast');el.textContent=msg;el.style.display='block';setTimeout(()=>el.style.display='none',2800)}
function showAuth(mode){authMode=mode;document.getElementById('password').autocomplete=mode==='login'?'current-password':'new-password';document.getElementById('authModal').classList.add('show');document.getElementById('authTitle').textContent=mode==='login'?'Log in':'Create your account';document.getElementById('authSubmit').textContent=mode==='login'?'Log in':'Create account';document.getElementById('nameField').classList.toggle('hidden',mode==='login');document.getElementById('roleField').classList.toggle('hidden',mode==='login');if(mode==='register')document.getElementById('role').value='Participant';document.getElementById('authSwitch').innerHTML=mode==='login'?'New here? <a onclick="showAuth(\'register\')">Create an account</a>':'Already registered? <a onclick="showAuth(\'login\')">Log in</a>';document.getElementById('authError').textContent=''}function hideAuth(){document.getElementById('authModal').classList.remove('show')}
document.getElementById('authForm').addEventListener('submit',async e=>{e.preventDefault();const body={email:email.value,password:password.value};if(authMode==='register'){body.fullName=fullName.value;body.role=role.value}try{const d=await request('/auth/'+(authMode==='login'?'login':'register'),{method:'POST',body:JSON.stringify(body)});token=d.token;currentUser=d.user;localStorage.setItem('hf_token',token);localStorage.setItem('hf_user',JSON.stringify(currentUser));hideAuth();renderUser();toast('Welcome, '+currentUser.name);loadDashboard();showTeamInvite()}catch(err){document.getElementById('authError').textContent=err.message}});
function canHostHackathons() {
    return ['Organizer', 'Administrator'].includes(currentUser?.role);
}

function openWorkspace() {
    if (!currentUser) {
        showAuth('register');
        return;
    }
    const heading = document.querySelector('#dashboard h2');
    heading?.focus();
    heading?.scrollIntoView({ block: 'center' });
}

function hostHackathon() {
    if (!currentUser) {
        showAuth('register');
        document.getElementById('role').value = 'Organizer';
        return;
    }
    if (!canHostHackathons()) return;
    location.href = '/staff.html#createEvent';
}

function renderUser(){
    document.getElementById('hostHackathonButton').hidden = Boolean(currentUser) && !canHostHackathons();
    document.getElementById('heroAccountAction').textContent = currentUser ? 'Go to workspace' : 'Create an account';
    document.getElementById('footerAccountAction').textContent = currentUser ? 'Go to workspace' : 'Join HackForge';
    document.getElementById('matches').innerHTML = currentUser
        ? '<p class="muted">Select Find teammates to see your matches.</p>'
        : '<p class="muted">Log in to see teammate matches based on your skills.</p>';
    const el=document.getElementById('navUser');if(!currentUser){el.innerHTML='<button class="outline" onclick="showAuth(\'login\')">Log in</button><button onclick="showAuth(\'register\')">Get started</button>';document.getElementById('dashboard')?.remove();return}el.innerHTML=`<span>${esc(currentUser.name)} · ${esc(currentUser.role)}</span><button class="outline" onclick="logout()">Log out</button>`;}
function logout(){document.getElementById("passDialog").close();token='';currentUser=null;localStorage.removeItem('hf_token');localStorage.removeItem('hf_user');renderUser();toast('Logged out')}
function esc(s){return String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]))}
const hackathonGrid = document.getElementById('hackathonGrid');
const hackathonFilters = document.getElementById('hackathonFilters');
const hackathonSearch = document.getElementById('hackathonSearch');
const hackathonCategory = document.getElementById('hackathonCategory');
const openRegistration = document.getElementById('openRegistration');
const hackathonCount = document.getElementById('hackathonCount');

hackathonSearch.addEventListener('input', renderHackathons);
hackathonCategory.addEventListener('change', renderHackathons);
openRegistration.addEventListener('change', renderHackathons);
document.getElementById('clearHackathonFilters').addEventListener('click', () => {
    hackathonSearch.value = '';
    hackathonCategory.value = '';
    openRegistration.checked = false;
    renderHackathons();
    hackathonSearch.focus();
});

function registrationIsOpen(deadline, now) {
    // SQL Server returns dates without an offset. The API stores deadlines in UTC.
    const utcDeadline = /(?:Z|[+-]\d{2}:\d{2})$/i.test(deadline) ? deadline : deadline + 'Z';
    return Date.parse(utcDeadline) >= now;
}

function renderHackathons() {
    const terms = hackathonSearch.value.trim().toLowerCase().split(/\s+/).filter(Boolean);
    const category = hackathonCategory.value;
    const now = Date.now();
    const results = hackathons.filter(h => {
        const searchable = [h.title, h.description, h.category, h.location].join(' ').toLowerCase();
        return (!category || h.category === category)
            && (!openRegistration.checked || registrationIsOpen(h.registrationDeadline, now))
            && terms.every(term => searchable.includes(term));
    });

    hackathonCount.textContent = hackathons.length
        ? `Showing ${results.length} of ${hackathons.length} hackathons`
        : '';
    hackathonGrid.innerHTML = results.map(h => {
        const open = registrationIsOpen(h.registrationDeadline, now);
        return `<article class="hack-card">
            <span class="category">${esc(h.category)}</span>
            <h3>${esc(h.title)}</h3>
            <p>${esc(h.description)}</p>
            <div class="card-meta">${esc(h.location)} · ${new Date(h.startDate).toLocaleDateString()} · ${h.teams} teams</div>
            <p class="registration-status">${open ? 'Registration open' : 'Registration closed'}</p>
            <div class="hackathon-actions">
                <a class="button" href="/event.html?id=${h.id}">Event details</a><button class="outline" onclick="viewProjects(${h.id})">View projects</button>
                ${open ? `<button onclick="registerForHackathon(${h.id}, this)">Register</button>` : ''}
                ${open ? `<button class="outline" onclick="createTeam(${h.id})">Join with a team</button>` : ''}
            </div>
        </article>`;
    }).join('') || (hackathons.length
        ? '<p class="muted">No hackathons match your filters.</p>'
        : '<p class="muted">No published hackathons yet.</p>');
}

async function loadHackathons() {
    hackathonFilters.hidden = true;
    hackathonCount.textContent = 'Loading hackathons…';
    hackathonGrid.replaceChildren();
    try {
        hackathons = await request('/hackathons');
        const selectedCategory = hackathonCategory.value;
        const categories = [...new Set(hackathons.map(h => h.category).filter(Boolean))]
            .sort((a, b) => a.localeCompare(b));
        hackathonCategory.replaceChildren(
            new Option('All categories', ''),
            ...categories.map(category => new Option(category, category))
        );
        hackathonCategory.value = categories.includes(selectedCategory) ? selectedCategory : '';

        const leaderboard = document.getElementById('leaderHackathon');
        const selectedHackathon = leaderboard.value || new URLSearchParams(location.search).get('event');
        leaderboard.replaceChildren(
            new Option('Select a hackathon', ''),
            ...hackathons.map(h => new Option(h.title, h.id))
        );
        leaderboard.value = hackathons.some(h => String(h.id) === selectedHackathon) ? selectedHackathon : '';
        if (!leaderboard.value && hackathons.length === 1) leaderboard.value = String(hackathons[0].id);
        loadLeaderboard();
        document.getElementById('statHackathons').textContent = hackathons.length;
        document.getElementById('statTeams').textContent = hackathons.reduce((total, h) => total + h.teams, 0);
        hackathonFilters.hidden = !hackathons.length;
        renderHackathons();
    } catch {
        hackathonCount.textContent = 'Could not load hackathons.';
        const retry = document.createElement('button');
        retry.textContent = 'Try again';
        retry.addEventListener('click', loadHackathons);
        hackathonGrid.replaceChildren(retry);
    }
}
async function loadStats(){try{const d=await request('/dashboard');document.getElementById('statTeams').textContent=d.teams;document.getElementById('statProjects').textContent=d.projects}catch{}}
async function loadMatches(){if(!token){showAuth('login');return}try{const rows=await request('/users/me/matches');document.getElementById('matches').innerHTML=rows.map(u=>`<article class="match-card"><div class="score">${u.score}%</div><h3>${esc(u.name)}</h3><p>${esc(u.preferredRole||'Open to roles')}</p><p>${esc(u.sharedSkills.join(' · ')||'No shared skills yet')}</p></article>`).join('')||'<p class="muted">No matches yet. Add skills to your profile to improve matching.</p>'}catch(e){toast(e.message)}}
async function viewProjects(id){try{const rows=await request(`/hackathons/${id}/projects`);document.getElementById('projectList').innerHTML=rows.map(p=>`<article class="project-card"><span class="category">${esc(p.status)}</span><h3>${esc(p.title)}</h3><p>${esc(p.description)}</p><div class="card-meta">Team: ${esc(p.team)} ${safeProjectUrl(p.repositoryUrl)?`· <a href="${esc(safeProjectUrl(p.repositoryUrl))}" target="_blank" rel="noreferrer">Repository</a>`:''}</div></article>`).join('')||'<p class="muted">No projects submitted yet.</p>';location.hash='projects'}catch(e){toast(e.message)}}
const leaderSelect = document.getElementById('leaderHackathon');
const leaderStatus = document.getElementById('leaderStatus');
const leaderResults = document.getElementById('leaderResults');
const refreshRankings = document.getElementById('refreshRankings');
let leaderboardRequest = 0;

leaderSelect.addEventListener('change', loadLeaderboard);
refreshRankings.addEventListener('click', loadLeaderboard);
refreshRankings.disabled = true;

async function loadLeaderboard() {
    const sequence = ++leaderboardRequest;
    const id = leaderSelect.value;
    const title = leaderSelect.selectedOptions[0]?.textContent;
    leaderResults.replaceChildren();
    refreshRankings.disabled = true;
    if (!id) {
        leaderStatus.textContent = 'Choose a hackathon to see its rankings.';
        return;
    }

    leaderStatus.textContent = `Loading rankings for ${title}…`;
    try {
        const rows = await request(`/hackathons/${id}/leaderboard`);
        if (sequence !== leaderboardRequest) return;
        const ranked = rows.filter(row => row.judges > 0);
        if (!ranked.length) {
            leaderStatus.textContent = `No judged submissions yet for ${title}.`;
            return;
        }

        leaderStatus.textContent = `${ranked.length} ranked ${ranked.length === 1 ? 'project' : 'projects'} · ${title}`;
        const event = hackathons.find(h => String(h.id) === id);
        const endDate = event?.endDate || '';
        const utcEndDate = /(?:Z|[+-]\d{2}:\d{2})$/i.test(endDate) ? endDate : endDate + 'Z';
        const eventEnded = Date.parse(utcEndDate) <= Date.now();
        let position = 0;
        leaderResults.innerHTML = ranked.map((row, index) => {
            if (!index || row.score !== ranked[index - 1].score) position = index + 1;
            return `<div class="rank-row">
                <b>#${position}</b>
                <span>${esc(row.project)} <small>· ${esc(row.team)} · ${row.judges} ${row.judges === 1 ? 'evaluation' : 'evaluations'}</small>
                    ${eventEnded ? `<a class="rank-share" href="/team-results.html?event=${encodeURIComponent(id)}&amp;project=${encodeURIComponent(row.id)}">Team QR &amp; certificates</a>` : ''}
                </span>
                <strong>${Number(row.score).toFixed(2)}%</strong>
            </div>`;
        }).join('');
    } catch {
        if (sequence === leaderboardRequest) leaderStatus.textContent = `Could not load rankings for ${title}. Try again.`;
    } finally {
        if (sequence === leaderboardRequest) refreshRankings.disabled = false;
    }
}
async function createTeam(hackathonId){if(!token){showAuth('login');return}const name=prompt('Choose a team name');if(!name)return;try{const t=await request('/teams',{method:'POST',body:JSON.stringify({name,hackathonId})});toast('Team created: '+t.name);loadStats()}catch(e){toast(e.message)}}
async function loadDashboard(){if(!token)return;let box=document.getElementById('dashboard');if(!box){box=document.createElement('section');box.id='dashboard';box.className='dashboard';document.querySelector('main').prepend(box)}box.innerHTML=`<p class="eyebrow">YOUR WORKSPACE</p><h2 tabindex="-1" style="font:600 30px 'Space Grotesk'">Welcome back, ${esc(currentUser.name)}</h2><div class="dash-actions"><button onclick="profileForm()">Edit profile</button><button class="outline" onclick="openProfileLinks()">Profile links</button><button class="outline" onclick="openAccountSecurity()">Account security</button><button onclick="openSkills()">My skills</button><button onclick="openPasses()">My passes</button><button class="outline" onclick="openNotifications()">Notifications</button><a class="button outline" href="/staff.html">${currentUser.role === 'Judge' ? 'Judge workspace' : canHostHackathons() ? 'Admin panel' : 'Volunteer check-in'}</a><button onclick="loadMatches()">Find teammates</button><button onclick="projectForm()">Team projects</button><button class="outline" onclick="openMyTeams()">My teams</button><button class="outline" onclick="showInvites()">Invitations</button>${['Organizer','Administrator'].includes(currentUser.role)?'<button onclick="hostHackathon()">Create hackathon</button>':''}</div><div id="dashForm"></div><div id="dashInfo" class="muted" style="margin-top:15px"></div>`;try{const d=await request('/dashboard');document.getElementById('dashInfo').textContent=`${d.myTeams} team memberships · ${d.pendingInvitations} pending invitations · ${d.projects} projects`;loadStats()}catch(e){}}
function profileForm(){document.getElementById('dashForm').innerHTML=`<form class="dash-form" onsubmit="saveProfile(event)"><h3>Participant profile</h3><label>Short bio</label><textarea id="bio" placeholder="What do you like building?"></textarea><label>Preferred role</label><input id="preferredRole" placeholder="Backend developer, designer…"><label>Interests</label><input id="interests" placeholder="AI, web, robotics…"><button>Save profile</button></form>`;request('/users/me').then(u=>{bio.value=u.bio||'';preferredRole.value=u.preferredRole||'';interests.value=u.interests||''}).catch(e=>toast(e.message))}
async function saveProfile(e){e.preventDefault();try{await request('/users/me',{method:'PUT',body:JSON.stringify({bio:bio.value,preferredRole:preferredRole.value,interests:interests.value})});toast('Profile saved')}catch(e){toast(e.message)}}
async function showInvites(){try{const a=await request('/invitations/me');document.getElementById('dashForm').innerHTML=a.map(x=>`<div class="dash-form"><b>${esc(x.team)}</b><p>Team invitation</p><button onclick="respondInvite(${x.id},true)">Accept</button> <button class="outline" onclick="respondInvite(${x.id},false)">Decline</button></div>`).join('')||'<p class="muted">No pending invitations.</p>'}catch(e){toast(e.message)}}
async function respondInvite(id,accept){try{await request(`/invitations/${id}/respond?accept=${accept}`,{method:'POST'});toast(accept?'Invitation accepted':'Invitation declined');showInvites()}catch(e){toast(e.message)}}
renderUser();loadHackathons();if(token)loadDashboard();

async function projectForm() {
    const box = document.getElementById('dashForm');
    try {
        const [teams, projects] = await Promise.all([request('/users/me/teams'), request('/users/me/projects')]);
        if (!box.isConnected) return;
        const unusedTeams = teams.filter(team => !projects.some(project => project.teamId === team.id));
        box.innerHTML = `<section class="dash-form"><h3>Team projects</h3>
            <p id="projectStatus" role="status"></p>
            ${projects.map(project => `<p><strong>${esc(project.title)}</strong> · ${esc(project.status)}
                ${project.status === 'Draft' ? `<button type="button" class="outline" onclick="editTeamProject(${project.id})">Edit draft</button> <button type="button" class="outline" onclick="submitSavedProject(${project.id}, this)">Submit for judging</button>` : ''}
            </p>`).join('')}
            ${unusedTeams.length ? `<form onsubmit="saveProject(event)">
                <label>Team<select name="teamId">${unusedTeams.map(team => `<option value="${team.id}">${esc(team.name)}</option>`).join('')}</select></label>
                <label>Project title<input name="title" required maxlength="160"></label>
                <label>Description<textarea name="description" maxlength="2500"></textarea></label>
                <label>Repository URL<input name="repositoryUrl" type="url" maxlength="500"></label>
                <label>Demo URL<input name="demoUrl" type="url" maxlength="500"></label>
                <label>Video link<input name="videoUrl" type="url" maxlength="500" placeholder="https://"></label>
                <label>Screenshot link<input name="screenshotUrl" type="url" maxlength="500" placeholder="https://"></label>
                <button>Save draft</button>
            </form>` : ''}
            ${teams.length ? '' : '<p>Create or join a team to submit a project.</p>'}</section>`;
    } catch (error) {
        toast(error.message);
    }
}

async function saveProject(event) {
    event.preventDefault();
    const form = event.currentTarget;
    const data = Object.fromEntries(new FormData(form));
    data.teamId = Number(data.teamId);
    const button = form.querySelector('button');
    button.disabled = true;
    try {
        await request('/projects', { method: 'POST', body: JSON.stringify(data) });
        await projectForm();
        toast('Draft saved. Submit it when you are ready for judging.');
    } catch (error) {
        toast(error.message);
        button.disabled = false;
    }
}

async function editTeamProject(id) {
    const box = document.getElementById('dashForm');
    try {
        const project = (await request('/users/me/projects')).find(row => row.id === id);
        if (!project || !box.isConnected) return;
        box.innerHTML = `<form class="dash-form" id="editTeamProject">
            <h3>Edit project draft</h3>
            <label>Title<input name="title" required maxlength="160"></label>
            <label>Description<textarea name="description" maxlength="2500"></textarea></label>
            <label>Repository URL<input type="url" name="repositoryUrl" maxlength="500"></label>
            <label>Demo URL<input type="url" name="demoUrl" maxlength="500"></label>
            <label>Video link<input name="videoUrl" type="url" maxlength="500" placeholder="https://"></label>
            <label>Screenshot link<input name="screenshotUrl" type="url" maxlength="500" placeholder="https://"></label>
            <div class="hackathon-actions"><button>Save changes</button><button type="button" class="outline" onclick="projectForm()">Cancel</button></div>
            <p role="status"></p>
        </form>`;
        const form = box.querySelector('form');
        for (const key of ['title','description','repositoryUrl','demoUrl','videoUrl','screenshotUrl']) form.elements[key].value = project[key] || '';
        form.elements.title.focus();
        form.addEventListener('submit', async event => {
            event.preventDefault();
            const button = form.querySelector('button');
            button.disabled = true;
            try {
                await request(`/projects/${id}`, { method: 'PUT', body: JSON.stringify(Object.fromEntries(new FormData(form))) });
                await projectForm();
                toast('Project draft updated.');
            } catch (error) {
                form.querySelector('[role="status"]').textContent = error.message;
                button.disabled = false;
            }
        });
    } catch (error) {
        toast(error.message);
    }
}

function safeProjectUrl(value) {
    try {
        const url = new URL(value);
        return ['http:', 'https:'].includes(url.protocol) ? url.href : '';
    } catch {
        return '';
    }
}
async function submitSavedProject(id, button) {
    button.disabled = true;
    try {
        await request(`/projects/${id}/submit`, { method: 'POST' });
        await projectForm();
        toast('Project submitted for judging.');
    } catch (error) {
        toast(error.message);
        button.disabled = false;
    }
}

fetch('/api/auth/google/status')
    .then(response => response.ok ? response.json() : null)
    .then(status => { document.getElementById('googleSignIn').hidden = !status?.enabled; })
    .catch(() => {});

fetch('/api/auth/github/status').then(response => response.json())
    .then(status => { document.getElementById('githubSignIn').hidden = !status?.enabled; })
    .catch(() => {});

async function openMyTeams() {
    const box = document.getElementById('dashForm');
    try {
        const teams = await request('/users/me/teams');
        if (!box.isConnected) return;
        box.innerHTML = '<section class="dash-form"><h3>My teams</h3><p id="teamInviteStatus" role="status"></p><div id="myTeamList"></div></section>';
        const list = box.querySelector('#myTeamList');
        if (!teams.length) list.textContent = 'Create a team from an open hackathon or accept a team invitation.';
        for (const team of teams) {
            const section = document.createElement('section');
            const heading = document.createElement('h4');
            heading.textContent = team.name + ' · ' + team.role;
            section.append(heading);
            if (team.role === 'Leader') {
                const form = document.createElement('form');
                form.innerHTML = '<label>Invite a teammate by email<input type="email" name="email" maxlength="180" required></label><button>Send invitation</button>';
                form.addEventListener('submit', async event => {
                    event.preventDefault();
                    const button = form.querySelector('button');
                    const status = box.querySelector('#teamInviteStatus');
                    button.disabled = true;
                    try {
                        const result = await request(`/teams/${team.id}/invite-by-email`, {
                            method: 'POST', body: JSON.stringify({ email: form.elements.email.value.trim() })
                        });
                        status.textContent = result.message;
                        form.reset();
                    } catch (error) {
                        status.textContent = error.message;
                    } finally {
                        button.disabled = false;
                    }
                });
                section.append(form);
                const share = document.createElement('button');
                share.className = 'outline';
                share.textContent = 'Create invite link';
                share.addEventListener('click', async () => {
                    const status = box.querySelector('#teamInviteStatus');
                    share.disabled = true;
                    try {
                        const result = await request('/teams/' + team.id + '/invite-link', { method: 'POST' });
                        const url = new URL(result.path, location.origin);
                        const link = document.createElement('a');
                        link.href = url.href;
                        link.textContent = url.href;
                        status.replaceChildren(document.createTextNode('Share this link with your teammates. It expires in 48 hours. '), link);
                    } catch (error) {
                        status.textContent = error.message;
                    } finally {
                        share.disabled = false;
                    }
                });
                section.append(share);
                const joinRequests = document.createElement('button');
                joinRequests.className = 'outline';
                joinRequests.textContent = 'Review join requests';
                joinRequests.onclick = () => showJoinRequests(team);
                section.append(joinRequests);
            }
            const discussion = document.createElement('button');
            discussion.className = 'outline';
            discussion.textContent = 'Team discussion';
            discussion.addEventListener('click', () => openTeamDiscussion(team));
            section.append(discussion);
            list.append(section);
        }
    } catch (error) {
        toast(error.message);
    }
}

async function openSkills() {
    const box = document.getElementById('dashForm');
    try {
        const [profile, catalog] = await Promise.all([request('/users/me'), request('/skills')]);
        if (!box.isConnected) return;
        box.innerHTML = '<section class="dash-form"><h3>My skills</h3><p id="skillStatus" role="status"></p><ul id="mySkillList"></ul><form id="mySkillForm"><label>Skill<select name="skill" required></select></label><label>Proficiency<select name="level"><option value="1">1 · Beginner</option><option value="2">2</option><option value="3" selected>3 · Intermediate</option><option value="4">4</option><option value="5">5 · Advanced</option></select></label><button>Save skill</button></form></section>';
        const form = box.querySelector('#mySkillForm');
        const status = box.querySelector('#skillStatus');
        const list = box.querySelector('#mySkillList');
        for (const skill of profile.skills) {
            const item = document.createElement('li');
            item.textContent = skill.name + ' · ' + skill.level + '/5 ';
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.className = 'outline';
            remove.textContent = 'Remove';
            remove.addEventListener('click', async () => {
                remove.disabled = true;
                try {
                    await request(`/users/me/skills/${skill.id}`, { method: 'DELETE' });
                    await openSkills();
                } catch (error) {
                    status.textContent = error.message;
                    remove.disabled = false;
                }
            });
            item.append(remove);
            list.append(item);
        }
        if (!catalog.length) {
            status.textContent = 'The skill catalog is empty.';
            form.hidden = true;
            return;
        }
        form.elements.skill.replaceChildren(...catalog.map(skill => new Option(skill.name, skill.id)));
        form.addEventListener('submit', async event => {
            event.preventDefault();
            const save = form.querySelector('button');
            save.disabled = true;
            try {
                await request('/users/me/skills', {
                    method: 'POST',
                    body: JSON.stringify({ skillId: Number(form.elements.skill.value), level: Number(form.elements.level.value) })
                });
                await openSkills();
            } catch (error) {
                status.textContent = error.message;
                save.disabled = false;
            }
        });
    } catch (error) {
        toast(error.message);
    }
}
async function openProfileLinks() {
    const box = document.getElementById('dashForm');
    try {
        const links = await request('/users/me/links');
        if (!box.isConnected) return;
        box.innerHTML = `<form class="dash-form" id="profileLinksForm">
            <h3>Profile links</h3><label>GitHub profile<input name="gitHubUrl" type="url" maxlength="500"></label>
            <label>LinkedIn profile<input name="linkedInUrl" type="url" maxlength="500"></label>
            <label>Avatar image URL<input name="avatarUrl" type="url" maxlength="500"></label>
            <button>Save profile links</button><p role="status"></p>
        </form>`;
        const form = box.querySelector('form');
        const keys = ['gitHubUrl','linkedInUrl','avatarUrl'];
        for (const key of keys) form.elements[key].value = links[key] || '';
        const status = form.querySelector('[role="status"]');
        form.addEventListener('submit', async event => {
            event.preventDefault();
            const save = form.querySelector('button');
            save.disabled = true;
            try {
                await request('/users/me/links', { method: 'PUT', body: JSON.stringify(Object.fromEntries(new FormData(form))) });
                status.textContent = 'Profile links saved.';
            } catch (error) {
                status.textContent = error.message;
            } finally {
                save.disabled = false;
            }
        });
        if (links.avatarUrl) {
            const avatar = document.createElement('img');
            avatar.src = links.avatarUrl;
            avatar.alt = 'Your profile avatar';
            avatar.referrerPolicy = 'no-referrer';
            avatar.width = avatar.height = 56;
            form.insertBefore(avatar, form.children[1]);
        }
    } catch (error) {
        toast(error.message);
    }
}

async function openAccountSecurity() {
    const box = document.getElementById('dashForm');
    box.innerHTML = '<h3>Account security</h3><p role="status">Loading email status…</p>';
    const status = box.querySelector('[role="status"]');
    try {
        const account = await request('/account/status');
        status.textContent = account.emailVerified ? 'Email verified.' : 'Your email is awaiting verification.';
        if (account.emailVerified) {
            const closure = document.createElement('button');
            closure.className = 'outline';
            closure.textContent = 'Request account closure';
            closure.onclick = async () => {
                closure.disabled = true;
                try {
                    const result = await request('/account/request-closure', { method: 'POST' });
                    status.textContent = result.message;
                } catch (error) {
                    status.textContent = error.message;
                } finally {
                    closure.disabled = false;
                }
            };
            box.append(closure);
            return;
        }
        const button = document.createElement('button');
        button.textContent = 'Email me a verification link';
        button.addEventListener('click', async () => {
            button.disabled = true;
            try {
                const response = await request('/account/request-verification', { method: 'POST' });
                status.textContent = response.message;
            } catch (error) {
                status.textContent = error.message;
            } finally {
                button.disabled = false;
            }
        });
        box.append(button);
    } catch (error) {
        status.textContent = error.message;
    }
}

async function openTeamDiscussion(team, before = '') {
    const box = document.getElementById('dashForm');
    box.innerHTML = `<section class="dash-form">
        <button type="button" id="backToTeams" class="outline">Back to my teams</button>
        <h3>Team discussion</h3>
        <p id="discussionStatus" role="status">Loading messages…</p>
        <div id="discussionPosts"></div>
        <button type="button" id="olderPosts" class="outline" hidden>Older messages</button>
        <button type="button" id="refreshPosts" class="outline">Latest messages</button>
        <form id="discussionForm">
            <label>Message<textarea name="body" maxlength="1600"></textarea></label>
            <label>Shared resource URL <input type="url" name="resourceUrl" maxlength="500" placeholder="https://"></label>
            <button>Post to team</button>
        </form>
    </section>`;
    const section = box.firstElementChild;
    const heading = section.querySelector('h3');
    heading.textContent = team.name + ' discussion';
    const status = section.querySelector('#discussionStatus');
    section.querySelector('#backToTeams').addEventListener('click', openMyTeams);
    section.querySelector('#refreshPosts').addEventListener('click', () => openTeamDiscussion(team));
    const path = '/teams/' + team.id + '/discussion';
    const form = section.querySelector('#discussionForm');
    form.addEventListener('submit', async event => {
        event.preventDefault();
        const submit = form.querySelector('button');
        submit.disabled = true;
        try {
            await request(path, {
                method: 'POST',
                body: JSON.stringify({
                    body: form.elements.body.value,
                    resourceUrl: form.elements.resourceUrl.value
                })
            });
            if (section.isConnected) await openTeamDiscussion(team);
        } catch (error) {
            status.textContent = error.message;
        } finally {
            submit.disabled = false;
        }
    });

    try {
        const result = await request(path + (before ? '?before=' + encodeURIComponent(before) : ''));
        const posts = section.querySelector('#discussionPosts');
        status.textContent = result.posts.length ? '' : 'No messages yet.';
        for (const item of result.posts) {
            const article = document.createElement('article');
            const byline = document.createElement('strong');
            byline.textContent = item.author;
            article.append(byline);
            if (item.body) {
                const body = document.createElement('p');
                body.textContent = item.body;
                article.append(body);
            }
            if (item.resourceUrl.startsWith('https://')) {
                const link = document.createElement('a');
                link.href = item.resourceUrl;
                link.target = '_blank';
                link.rel = 'noreferrer';
                link.textContent = 'Open shared resource';
                article.append(link);
            }
            if (item.mine || team.role === 'Leader') {
                const remove = document.createElement('button');
                remove.className = 'outline';
                remove.textContent = 'Remove message';
                remove.addEventListener('click', async () => {
                    if (!confirm('Remove this message from your team discussion?')) return;
                    try {
                        await request(path + '/' + item.id, { method: 'DELETE' });
                        if (section.isConnected) await openTeamDiscussion(team, before);
                    } catch (error) {
                        status.textContent = error.message;
                    }
                });
                article.append(document.createTextNode(' '), remove);
            }
            posts.append(article, document.createElement('hr'));
        }

        if (result.next) {
            const older = section.querySelector('#olderPosts');
            older.hidden = false;
            older.addEventListener('click', () => openTeamDiscussion(team, result.next));
        }
    } catch (error) {
        status.textContent = error.message;
    }
}

async function openNotifications() {
    const box = document.getElementById('dashForm');
    box.innerHTML = `<section class="dash-form">
        <h3>Notifications</h3>
        <form><label><input name="updates" type="checkbox"> Show announcements from events I registered for</label>
        <button disabled>Save preference</button></form>
        <p role="status">Loading notifications…</p>
        <div class="notification-list"></div>
    </section>`;
    const section = box.firstElementChild;
    const form = section.querySelector('form');
    const button = form.querySelector('button');
    const status = section.querySelector('[role="status"]');
    async function refresh(saved = false) {
        const data = await request('/account/notifications');
        form.elements.updates.checked = data.eventAnnouncements;
        const list = section.querySelector('.notification-list');
        list.replaceChildren(...data.announcements.map(item => {
            const card = document.createElement('article');
            const link = document.createElement('a');
            link.href = '/event.html?id=' + encodeURIComponent(item.hackathonId);
            link.textContent = item.title;
            const content = document.createElement('p');
            content.textContent = item.content;
            card.append(link, content);
            return card;
        }));
        status.textContent = saved ? 'Preference saved.' : data.announcements.length ? '' :
            data.eventAnnouncements ? 'No event announcements yet.' : 'Event announcements are turned off.';
        button.disabled = false;
    }
    form.addEventListener('submit', async event => {
        event.preventDefault();
        button.disabled = true;
        try {
            await request('/account/notifications', {
                method: 'PUT', body: JSON.stringify({ eventAnnouncements: form.elements.updates.checked })
            });
            await refresh(true);
        } catch (error) {
            status.textContent = error.message;
            button.disabled = false;
        }
    });
    try {
        await refresh();
    } catch (error) {
        status.textContent = error.message;
    }
}

function showTeamInvite() {
    const invite = /^#join-team=(\d+)\.([\w.-]+)$/.exec(location.hash || sessionStorage.getItem('hf_team_invite') || '');
    if (!invite) return;
    const dialog = document.getElementById('teamInviteDialog');
    if (dialog.open) return;
    const status = dialog.querySelector('[role="status"]');
    const join = dialog.querySelector('#joinTeamFromLink');
    status.textContent = 'Sign in as a participant to join the team.';
    join.disabled = false;
    join.onclick = async () => {
        if (!token) {
            sessionStorage.setItem('hf_team_invite', invite[0]);
            dialog.close();
            showAuth('login');
            return;
        }
        join.disabled = true;
        try {
            const team = await request('/teams/' + invite[1] + '/invite-link/accept', {
                method: 'POST', body: JSON.stringify({ token: invite[2] })
            });
            sessionStorage.removeItem('hf_team_invite');
            history.replaceState(null, '', location.pathname + location.search);
            dialog.close();
            await loadDashboard();
            await openMyTeams();
            toast('Joined ' + team.name + '.');
        } catch (error) {
            status.textContent = error.message;
            join.disabled = false;
        }
    };
    if (token) status.textContent = 'Confirm that you want to join this team.';
    dialog.showModal();
}
showTeamInvite();
window.addEventListener('hashchange', showTeamInvite);

async function showJoinRequests(team) {
    const container = document.getElementById('dashForm');
    container.innerHTML = '<section class="dash-form"><h3>Join requests</h3><p role="status">Loading requests…</p><ul></ul><button type="button" class="outline">Back to teams</button></section>';
    const section = container.firstElementChild;
    const status = section.querySelector('[role="status"]');
    section.querySelector('button').onclick = openMyTeams;
    const path = '/teams/' + team.id + '/join-requests';
    try {
        const rows = await request(path);
        status.textContent = rows.length ? '' : 'No pending join requests.';
        for (const item of rows) {
            const row = document.createElement('li');
            row.textContent = item.name + ' ';
            for (const approve of [true, false]) {
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'outline';
                button.textContent = approve ? 'Approve' : 'Decline';
                button.onclick = async () => {
                    button.disabled = true;
                    try {
                        await request(path + '/' + item.id, { method: 'PUT', body: JSON.stringify({ approve }) });
                        if (section.isConnected) await showJoinRequests(team);
                    } catch (error) {
                        status.textContent = error.message;
                        button.disabled = false;
                    }
                };
                row.append(button);
            }
            section.querySelector('ul').append(row);
        }
    } catch (error) {
        status.textContent = error.message;
    }
}
