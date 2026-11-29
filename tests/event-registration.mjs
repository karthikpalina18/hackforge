import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { mkdtemp, readdir, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { setTimeout } from 'node:timers/promises';

const directory = await mkdtemp(join(tmpdir(), 'hackforge-smoke-'));
const password = randomBytes(24).toString('hex');
const mail = join(directory, 'mail');
const app = spawn('dotnet', ['bin/Debug/net10.0/HackForge.dll'], {
  env: {
    ...process.env,
    ASPNETCORE_ENVIRONMENT: 'Development',
    ASPNETCORE_URLS: 'http://127.0.0.1:0',
    RAILWAY_PUBLIC_DOMAIN: '127.0.0.1',
    Google__ClientId: 'local-smoke-google',
    Google__ClientSecret: 'local-smoke-placeholder',
    GitHub__ClientId: 'local-smoke-github',
    GitHub__ClientSecret: 'local-smoke-placeholder',
    Demo__Enabled: 'true',
    Demo__Password: password,
    Demo__Database: join(directory, 'smoke.db'),
    Jwt__Key: randomBytes(32).toString('hex'),
    Mail__Mode: 'Pickup',
    Mail__PickupDirectory: mail
  }
});
let logs = '';
app.stdout.on('data', chunk => { logs += chunk; });
app.stderr.on('data', chunk => { logs += chunk; });

try {
  let baseUrl;
  for (let attempt = 0; attempt < 120 && app.exitCode === null; attempt++) {
    baseUrl = /Now listening on: (http:\/\/127\.0\.0\.1:\d+)/.exec(logs)?.[1];
    if (baseUrl) break;
    await setTimeout(250);
  }
  assert.ok(baseUrl, 'The isolated demo app must start');
  const request = (path, { method = 'GET', token, payload } = {}) =>
    fetch(baseUrl + '/api' + path, {
      method,
      headers: {
        ...(token && { Authorization: 'Bearer ' + token }),
        ...(payload && { 'Content-Type': 'application/json' })
      },
      body: payload && JSON.stringify(payload)
    });
  async function login(account) {
    const response = await request('/auth/login', {
      method: 'POST', payload: { email: account + '@hackforge.test', password }
    });
    assert.equal(response.status, 200);
    return (await response.json()).token;
  }
  for (const [provider, expectedHost] of [['google', 'accounts.google.com'], ['github', 'github.com']]) {
    const url = baseUrl + '/api/auth/' + provider;
    const secure = { 'X-Forwarded-Proto': 'https' };
    assert.equal((await (await fetch(url + '/status')).json()).enabled, false);
    assert.equal((await (await fetch(url + '/status', { headers: secure })).json()).enabled, true);
    const challenge = await fetch(url, { headers: secure, redirect: 'manual' });
    assert.equal(challenge.status, 302);
    const location = new URL(challenge.headers.get('location'));
    assert.equal(location.hostname, expectedHost);
    assert.equal(location.searchParams.get('redirect_uri'), baseUrl.replace('http:', 'https:') + '/signin-' + provider);
    assert.ok(location.searchParams.get('state'));
    assert.equal(location.searchParams.get('code_challenge_method'), 'S256');
    assert.match(challenge.headers.get('set-cookie'), /secure/i);
  }
  console.log('Google and GitHub OAuth initiation, HTTPS callbacks, state, and PKCE passed.');
  const organizer = await login('organizer');
  const participant = await login('participant');
  const designer = await login('designer');
  const events = await (await request('/hackathons')).json();
  const event = events.find(item => item.title === 'Climate Build Weekend');
  assert.ok(event);
  const readiness = await fetch(baseUrl + '/health/ready');
  assert.equal(readiness.status, 200);
  assert.equal((await readiness.json()).status, 'ready');
  assert.equal((await fetch(baseUrl + '/health/live')).status, 200);
  assert.equal((await request('/admin/accounts')).status, 401);
  assert.equal((await request('/admin/accounts', { token: organizer })).status, 403);
  assert.equal((await request('/admin/accounts/1/role', { method: 'PUT', token: organizer, payload: { role: 'Judge' } })).status, 403);
  assert.equal((await request('/admin/audit')).status, 401);
  assert.equal((await request('/admin/audit', { token: organizer })).status, 403);

  const mobilityEvent = events.find(item => item.title === 'City Mobility Sprint');
  const mobilityRankings = await (await request('/hackathons/' + mobilityEvent.id + '/leaderboard')).json();
  assert.equal(mobilityRankings[0].score, 90);
  assert.equal(mobilityRankings[0].judges, 1);
  const showcase = events.find(item => item.title === 'Civic Tech Showcase');
  const showcaseRankings = await (await request('/hackathons/' + showcase.id + '/leaderboard')).json();
  assert.equal(showcaseRankings.length, 10);
  assert.ok(showcaseRankings.every(result => result.judges === 2 && result.score >= 55 && result.score <= 100));
  console.log('Health checks, restricted audit access, and normalized judging passed.');
  const path = '/hackathons/' + event.id;
  const sponsorPrize = { name: 'Accessibility award', sponsor: 'Civic Lab', challenge: 'Make public routes easier to use.' };
  const prizesPath = '/hackathons/' + mobilityEvent.id + '/sponsor-prizes';
  assert.equal((await request(prizesPath, { method: 'POST', token: participant, payload: sponsorPrize })).status, 403);
  const prize = await request(prizesPath, { method: 'POST', token: organizer, payload: sponsorPrize });
  assert.equal(prize.status, 201);
  const prizeId = (await prize.json()).id;
  const award = projectId => request(prizesPath + '/' + prizeId + '/winner', {
    method: 'PUT', token: organizer, payload: { projectId }
  });
  assert.equal((await award(showcaseRankings[0].id)).status, 400);
  assert.equal((await award(mobilityRankings[0].id)).status, 204);
  const publicPrizes = await (await request(prizesPath)).json();
  assert.equal(publicPrizes[0].winner, 'Street Signals');
  assert.equal(publicPrizes[0].sponsor, 'Civic Lab');
  console.log('Sponsor prize publishing, project scope, and winner visibility passed.');
  const details = { mode: 'Hybrid', registrationCapacity: 1, teamSizeLimit: 1 };
  assert.equal((await request(path + '/hub', { method: 'PUT', token: participant, payload: details })).status, 403);
  assert.equal((await request(path + '/hub', { method: 'PUT', token: organizer, payload: details })).status, 200);
  const hub = await (await request(path + '/hub')).json();
  assert.equal(hub.options.mode, 'Hybrid');
  assert.equal(hub.announcements[0].title, 'Check-in opens at 8:30');
  const coOrganizerSignup = await request('/auth/register', {
    method: 'POST', payload: { fullName: 'Co Organizer', email: 'co-organizer@hackforge.test', password, role: 'Organizer' }
  });
  assert.equal(coOrganizerSignup.status, 200);
  const coOrganizer = await coOrganizerSignup.json();
  const coPath = path + '/co-organizers';
  assert.equal((await request(path + '/organizer-summary', { token: coOrganizer.token })).status, 403);
  assert.equal((await request(coPath, {
    method: 'POST', token: organizer, payload: { email: coOrganizer.user.email }
  })).status, 204);
  assert.equal((await request(coPath, { token: coOrganizer.token })).status, 403);
  assert.equal((await request(path + '/organizer-summary', { token: coOrganizer.token })).status, 200);
  const managedEvents = await (await request('/check-in/events', { token: coOrganizer.token })).json();
  const delegatedEvent = managedEvents.find(row => row.id === event.id);
  assert.equal(delegatedEvent.canManage, true);
  assert.equal(delegatedEvent.canDelegate, false);
  assert.equal((await request(path + '/judges', {
    method: 'POST', token: coOrganizer.token, payload: { email: 'judge@hackforge.test' }
  })).status, 403);
  assert.equal((await request(coPath + '/' + coOrganizer.user.id, { method: 'DELETE', token: organizer })).status, 204);
  assert.equal((await request(path + '/organizer-summary', { token: coOrganizer.token })).status, 403);
  console.log('Event-scoped co-organizer access, owner-only delegation, and revocation passed.');
  const registration = await request(path + '/register', { method: 'POST', token: participant });
  assert.equal(registration.status, 201);
  assert.equal((await registration.json()).emailStatus, 'captured');
  const qr = await request(path + '/pass/qr', { token: participant });
  assert.equal(qr.status, 200);
  assert.match(qr.headers.get('content-type'), /image\/png/);
  for (let attempt = 0; attempt < 2; attempt++) {
    const waitlist = await request(path + '/register', { method: 'POST', token: designer });
    assert.equal(waitlist.status, 202);
    assert.equal((await waitlist.json()).waitlisted, true);
  }
  const summary = await (await request(path + '/organizer-summary', { token: organizer })).json();
  assert.equal(summary.registrations, 1);
  assert.equal(summary.waitlisted, 1);
  assert.equal((await request(path + '/attendance.csv', { token: participant })).status, 403);
  const csv = await (await request(path + '/attendance.csv', { token: organizer })).text();
  assert.match(csv, /participant@hackforge\.test/);
  assert.doesNotMatch(csv, /designer@hackforge\.test/);
  assert.equal((await request('/account/notifications')).status, 401);
  const updates = await (await request('/account/notifications', { token: participant })).json();
  assert.equal(updates.eventAnnouncements, true);
  assert.equal(updates.announcements[0].title, 'Check-in opens at 8:30');
  const designerUpdates = await (await request('/account/notifications', { token: designer })).json();
  assert.deepEqual(designerUpdates.announcements, []);
  assert.equal((await request('/account/notifications', {
    method: 'PUT', token: participant, payload: { eventAnnouncements: false }
  })).status, 204);
  const optedOut = await (await request('/account/notifications', { token: participant })).json();
  assert.equal(optedOut.eventAnnouncements, false);
  assert.deepEqual(optedOut.announcements, []);
  console.log('Registration-scoped announcements and notification opt-out passed.');
  const questionPath = path + '/questions';
  assert.equal((await request(questionPath, { token: designer })).status, 403);
  const question = await request(questionPath, {
    method: 'POST', token: participant, payload: { question: 'When does check-in open?' }
  });
  assert.equal(question.status, 201);
  const questionId = (await question.json()).id;
  const answerPath = questionPath + '/' + questionId + '/answer';
  const answer = token => request(answerPath, {
    method: 'PUT', token, payload: { answer: 'At 8:30 local time.' }
  });
  assert.equal((await answer(participant)).status, 403);
  assert.equal((await answer(organizer)).status, 204);
  const questions = await (await request(questionPath, { token: participant })).json();
  assert.equal(questions.items[0].answer, 'At 8:30 local time.');
  assert.equal(questions.items[0].canRemove, true);
  assert.equal((await request(questionPath + '/' + questionId, { method: 'DELETE', token: participant })).status, 204);
  console.log('Event Q&A, registration-scoped access, and staff answers passed.');
  const messages = await readdir(mail);
  assert.equal(messages.length, 1);
  assert.match(await readFile(join(mail, messages[0]), 'utf8'), /Content-Type: image\/png/i);
  console.log('Event hub, authorization, capacity, waitlist, QR ticket, captured email, and CSV passed.');
  assert.equal((await request('/account/request-verification', { method: 'POST', token: participant })).status, 200);
  async function findLink(purpose, existingFiles) {
    const files = (await readdir(mail)).filter(file => !existingFiles.includes(file));
    assert.equal(files.length, 1);
    const mime = await readFile(join(mail, files[0]), 'utf8');
    const chunks = mime.split(/\r?\n\r?\n/);
    const plaintext = chunks.slice(1).join('\n\n').replace(/=\r?\n/g, '').replaceAll('=3D', '=');
    const decoded = /Content-Transfer-Encoding: base64/i.test(chunks[0])
      ? Buffer.from(plaintext, 'base64').toString('utf8') : plaintext;
    const link = new RegExp('account\\.html#' + purpose + '=([\\w.-]+)').exec(decoded);
    assert.ok(link, 'Account email should contain the requested link');
    return link[1];
  }
  const createdTeam = await request('/teams', {
    method: 'POST', token: participant, payload: { name: 'Smoke Team', hackathonId: event.id }
  });
  assert.equal(createdTeam.status, 200);
  const teamId = (await createdTeam.json()).id;
  const discussion = '/teams/' + teamId + '/discussion';
  assert.equal((await request(discussion, { token: designer })).status, 403);
  assert.equal((await request(discussion, {
    method: 'POST', token: participant, payload: { resourceUrl: 'javascript:alert(1)' }
  })).status, 400);
  const posted = await request(discussion, {
    method: 'POST', token: participant, payload: { body: 'A planning note', resourceUrl: 'https://example.com/notes' }
  });
  assert.equal(posted.status, 201);
  const postId = (await posted.json()).id;
  assert.equal((await (await request(discussion, { token: participant })).json()).posts[0].body, 'A planning note');
  assert.equal((await request(discussion + '/' + postId, { method: 'DELETE', token: designer })).status, 403);
  assert.equal((await request(discussion + '/' + postId, { method: 'DELETE', token: participant })).status, 204);
  console.log('Team discussion, resource validation, and access control passed.');
  const invalidMedia = await request('/projects', {
    method: 'POST', token: participant, payload: {
      teamId, title: 'Smoke project', description: 'Testing submission media', videoUrl: 'http://example.com/video'
    }
  });
  assert.equal(invalidMedia.status, 400);
  const draft = await request('/projects', {
    method: 'POST', token: participant, payload: {
      teamId, title: 'Smoke project', description: 'Testing submission media', videoUrl: 'https://example.com/video'
    }
  });
  assert.equal(draft.status, 200);
  const projectId = (await draft.json()).id;
  assert.equal((await request(path + '/projects')).status, 200);
  assert.deepEqual(await (await request(path + '/projects')).json(), []);
  assert.equal((await request('/projects/' + projectId, {
    method: 'PUT', token: participant, payload: {
      title: 'Smoke project', screenshotUrl: 'https://example.com/screenshot.png'
    }
  })).status, 204);
  assert.equal((await request('/projects/' + projectId + '/submit', { method: 'POST', token: participant })).status, 200);
  const gallery = await (await request(path + '/projects')).json();
  assert.equal(gallery[0].videoUrl, 'https://example.com/video');
  assert.equal(gallery[0].screenshotUrl, 'https://example.com/screenshot.png');
  console.log('Project video, screenshot links, and draft privacy passed.');
  const invitePath = '/teams/' + teamId + '/invite-link';
  assert.equal((await request(invitePath, { method: 'POST', token: designer })).status, 403);
  const shared = await request(invitePath, { method: 'POST', token: participant });
  assert.equal(shared.status, 200);
  const sharedPath = (await shared.json()).path;
  const linkToken = sharedPath.slice(sharedPath.indexOf('.') + 1);
  const acceptInvite = tokenValue => request(invitePath + '/accept', {
    method: 'POST', token: designer, payload: { token: tokenValue }
  });
  assert.equal((await acceptInvite(linkToken + 'x')).status, 400);
  assert.equal((await acceptInvite(linkToken)).status, 409);
  assert.equal((await request(path + '/hub', { method: 'PUT', token: organizer, payload: { ...details, teamSizeLimit: 2 } })).status, 200);
  assert.equal((await acceptInvite(linkToken)).status, 200);
  assert.equal((await acceptInvite(linkToken)).status, 200);
  console.log('Signed team links, tampering, capacity, and repeat acceptance passed.');
  const newcomerResponse = await request('/auth/register', {
    method: 'POST', payload: { fullName: 'New Teammate', email: 'new-teammate@hackforge.test', password }
  });
  assert.equal(newcomerResponse.status, 200);
  const newcomer = (await newcomerResponse.json()).token;
  const joinRequests = '/teams/' + teamId + '/join-requests';
  const sent = await request(joinRequests, { method: 'POST', token: newcomer });
  assert.equal(sent.status, 201);
  const joinRequestId = (await sent.json()).id;
  const duplicate = await request(joinRequests, { method: 'POST', token: newcomer });
  assert.equal(duplicate.status, 200);
  assert.equal((await duplicate.json()).id, joinRequestId);
  assert.equal((await request(joinRequests, { token: designer })).status, 403);
  assert.equal((await (await request(joinRequests, { token: participant })).json())[0].name, 'New Teammate');
  const approveRequest = token => request(joinRequests + '/' + joinRequestId, {
    method: 'PUT', token, payload: { approve: true }
  });
  assert.equal((await approveRequest(designer)).status, 403);
  assert.equal((await approveRequest(participant)).status, 409);
  assert.equal((await request(path + '/hub', { method: 'PUT', token: organizer, payload: { ...details, teamSizeLimit: 3 } })).status, 200);
  assert.equal((await approveRequest(participant)).status, 204);
  assert.equal((await (await request('/users/me/teams', { token: newcomer })).json())[0].id, teamId);
  console.log('Team join requests, capacity, duplicate submissions, and leader approval passed.');
  const verifyToken = await findLink('verify', messages);
  assert.equal((await request('/account/verify', { method: 'POST', payload: { token: verifyToken } })).status, 200);
  assert.equal((await (await request('/account/status', { token: participant })).json()).emailVerified, true);
  const beforeReset = await readdir(mail);
  assert.equal((await request('/account/request-reset', { method: 'POST', payload: { email: 'participant@hackforge.test' } })).status, 200);
  const resetToken = await findLink('reset', beforeReset);
  const reset = { method: 'POST', payload: { token: resetToken, password: randomBytes(24).toString('hex') } };
  assert.equal((await request('/account/reset', reset)).status, 200);
  assert.equal((await request('/account/reset', reset)).status, 400);
  assert.equal((await request('/account/status', { token: participant })).status, 401);
  const newLogin = await request('/auth/login', {
    method: 'POST', payload: { email: 'participant@hackforge.test', password: reset.payload.password }
  });
  assert.equal(newLogin.status, 200);
  console.log('Verification email, password reset, one-time use, and session revocation passed.');
  const approvalEvent = events.find(item => item.title === 'Accessible by Design');
  const approvalPath = '/hackathons/' + approvalEvent.id;
  const registrationPolicy = {
    method: 'PUT', token: organizer,
    payload: { questions: 'How would you contribute?\nWhat do you want to learn?', requiresApproval: true }
  };
  assert.equal((await request(approvalPath + '/registration-form', registrationPolicy)).status, 204);
  const publicForm = await (await request(approvalPath + '/registration-form')).json();
  assert.equal(publicForm.questions.length, 2);
  const application = { method: 'POST', token: designer, payload: { questions: publicForm.questions, answers: ['Product design', 'Accessibility testing'] } };
  assert.equal((await request(approvalPath + '/register', { ...application, payload: { questions: publicForm.questions, answers: [] } })).status, 400);
  assert.equal((await request(approvalPath + '/register', {
    ...application, payload: { ...application.payload, questions: ['Old question', publicForm.questions[1]] }
  })).status, 409);
  const submitted = await request(approvalPath + '/register', application);
  assert.equal(submitted.status, 202);
  assert.equal((await submitted.json()).pending, true);
  assert.equal((await request(approvalPath + '/pass/qr', { token: designer })).status, 404);
  assert.equal((await request(approvalPath + '/applications', { token: designer })).status, 403);
  const applications = await (await request(approvalPath + '/applications', { token: organizer })).json();
  assert.equal(applications.rows[0].answers[0].value, 'Product design');
  const decision = { method: 'PUT', token: organizer, payload: { approve: true } };
  const decisionPath = approvalPath + '/applications/' + applications.rows[0].userId;
  const approved = await request(decisionPath, decision);
  assert.equal(approved.status, 200);
  assert.equal((await approved.json()).emailStatus, 'captured');
  assert.equal((await request(approvalPath + '/pass/qr', { token: designer })).status, 200);
  assert.equal((await request(decisionPath, decision)).status, 409);
  console.log('Custom registration, private applications, approvals, and approved QR tickets passed.');
  const closedSession = (await newLogin.json()).token;
  const beforeClose = await readdir(mail);
  assert.equal((await request('/account/request-closure', { method: 'POST', token: closedSession })).status, 200);
  const closeToken = await findLink('close', beforeClose);
  const closeRequest = { method: 'POST', payload: { token: closeToken } };
  assert.equal((await request('/account/close', closeRequest)).status, 200);
  assert.equal((await request('/account/close', closeRequest)).status, 400);
  assert.equal((await request('/account/status', { token: closedSession })).status, 401);
  console.log('Email-confirmed account closure, token replay prevention, and session revocation passed.');
} catch (error) {
  console.error(logs.slice(-5000));
  throw error;
} finally {
  if (app.exitCode === null && app.signalCode === null) {
    const closed = new Promise(resolve => app.once('close', resolve));
    app.kill();
    await closed;
  }
  await rm(directory, { recursive: true, force: true });
}
