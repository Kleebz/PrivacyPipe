import test from 'node:test';
import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { randomBytes } from 'node:crypto';
import { chromium } from 'playwright';

const credential = randomBytes(32).toString('hex');
const caseId = '11111111-0031-4000-8000-000000000001';
const attemptId = '11111111-0031-4000-8000-000000000002';
const time = '2026-07-01T12:00:00Z';
const attempt = { id: attemptId, generation: 1, status: 9, outcome: 1, verification: 1, verificationCurrent: true, updatedAt: time };
const empty = { counts: { profiles: 0, cases: 0, openAttempts: 0, claimedOnlyRemovals: 0, verifiedRemovals: 0, noRecord: 0, pendingActions: 0, recurringCases: 0, discoveryRuns: 0 },
  cases: [], actions: [], casesTruncated: false, actionsTruncated: false };
const fixtures = { ...empty, counts: { ...empty.counts, profiles: 1, cases: 1, verifiedRemovals: 1, claimedOnlyRemovals: 2, noRecord: 3, recurringCases: 1 },
  cases: [{ id: caseId, profileId: '11111111-0031-4000-8000-000000000003', organization: 'fictional-broker', lastSeenAt: time, recurrences: 2, flag: 2, latest: attempt }] };
const ops = { databaseReachable: true, globallyPaused: true, dryRun: true, outboundEnabled: false,
  workers: [{ role: 'Standard', capability: 'Local fixture workflows', observation: 1 }, { role: 'Agent', capability: 'Mock only', observation: 2 }] };

async function fixtureServer(data, fail = false) {
  const mutations = [];
  const server = createServer(async (req, res) => {
    res.setHeader('Cache-Control', 'no-store');
    if (req.url?.startsWith('/api/')) {
      if (req.headers.authorization !== 'Bearer ' + credential) { res.writeHead(401).end(); return; }
      if (fail) { res.writeHead(503).end(); return; }
      let result;
      if (req.url === '/api/dashboard') result = data;
      else if (req.url === '/api/ops') result = ops;
      else if (req.url === '/api/maintenance?days=30') result = { groups: [], truncated: false };
      else if (req.url === '/api/dashboard/cases/' + caseId) result = { id: caseId, organization: 'fictional-broker', attempts: [attempt], history: [{ attemptId, revision: 2, status: 9, outcome: 1, verification: 1, updatedAt: time }], truncated: false };
      else if (req.url === '/api/profiles?limit=100') result = [{id:'11111111-0031-4000-8000-000000000003',kind:1,scope:7,status:1,version:'11111111-0031-4000-8000-000000000004',updatedAt:time}];
      else if (req.url === '/api/profiles/purge-capability') result = {available:true};
      else if (req.url?.startsWith('/api/pending-actions/') && req.method==='GET') {
        const notice = data.actions.find(a=>req.url === '/api/pending-actions/'+a.id);
        if(!notice){res.writeHead(404).end();return;}
        result = {notice,evidence:{value:'11111111-0031-4000-8000-000000000009'},destination:'https://review.fixture.invalid/form'};
      }
      else if (req.method==='POST' && (req.url?.endsWith('/purge') || req.url?.endsWith('/resolve'))) {
        let body='';for await(const chunk of req)body+=chunk;
        mutations.push({path:req.url,body:JSON.parse(body)});
        result={status:1};
      }
      else { res.writeHead(404).end(); return; }
      res.setHeader('Content-Type', 'application/json');
      res.end(JSON.stringify(result)); return;
    }
    let file;
    if (req.url === '/') {
      file = 'index.html';
      res.setHeader('Content-Security-Policy', "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'");
      res.setHeader('Content-Type', 'text/html');
    } else if (/^\/assets\/index-[A-Za-z0-9_-]{8,32}\.(js|css)$/.test(req.url ?? '')) {
      file = req.url.slice(1);
      res.setHeader('Content-Type', file.endsWith('.js') ? 'text/javascript' : 'text/css');
    } else { res.writeHead(404).end(); return; }
    try { res.end(await readFile(new URL('../dist/' + file, import.meta.url))); }
    catch { res.writeHead(404).end(); }
  });
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  return { mutations, url: 'http://127.0.0.1:' + server.address().port, close: () => new Promise(resolve => server.close(resolve)) };
}
async function withPage(data, fail, run) {
  const server = await fixtureServer(data, fail);
  const browser = await chromium.launch({ headless: true, timeout: 10000 });
  try {
    const context = await browser.newContext({ serviceWorkers: 'block', viewport: { width: 1280, height: 900 } });
    const page = await context.newPage();
    await context.route('**/*', route => route.request().url().startsWith(server.url + '/') ? route.continue() : route.abort());
    await page.goto(server.url);
    await run(page, context, server);
  } finally { await browser.close(); await server.close(); }
}
async function login(page, value = credential) {
  await page.getByLabel('Local operator credential').fill(value);
  await page.getByRole('button', { name: 'Open dashboard' }).click();
}
test('actual browser: populated dashboard, exact counts, history, responsive mobile and no stored credential', async () => {
  await withPage(fixtures, false, async (page, context) => {
    await login(page);
    await page.getByText('Verified removals', { exact: true }).waitFor();
    assert.match(await page.locator('.metric.positive').innerText(), /1/);
    assert.match(await page.locator('.metric.warning').innerText(), /2/);
    if (process.env.PRIVACYPIPE_DASHBOARD_TEST_SCREENSHOT) await page.screenshot({ path: process.env.PRIVACYPIPE_DASHBOARD_TEST_SCREENSHOT, fullPage: true });
    await page.getByRole('button', { name: 'Cases', exact: true }).click();
    await page.getByRole('button', { name: 'fictional-broker' }).click();
    await page.getByText('Attempt 1', { exact: true }).waitFor();
    assert.match(await page.locator('main').innerText(), /Verified removal/);
    assert.match(await page.locator('main').innerText(), /Repeated recurrence/);
    await page.setViewportSize({ width: 390, height: 800 });
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
    await page.getByRole('button', { name: 'Operations' }).click();
    await page.getByText('Not observed', { exact: true }).waitFor();
    assert.equal(await page.evaluate(() => localStorage.length + sessionStorage.length), 0);
    assert.equal((await context.cookies()).length, 0);
    assert.equal((await page.content()).includes(credential), false);
    await page.getByRole('button', { name: 'Sign out' }).click();
    await page.getByLabel('Local operator credential').waitFor();
    assert.equal(await page.getByLabel('Local operator credential').inputValue(), '');
  });
});
test('actual browser: empty and rejected operator credentials', async () => {
  await withPage(empty, false, async page => {
    await login(page, 'wrong-fictional-token');
    await page.getByRole('alert').waitFor();
    assert.match(await page.getByRole('alert').innerText(), /authorization/);
    await login(page);
    await page.getByText('No cases yet. Discovery activity will appear here.').waitFor();
    await page.getByRole('button', { name: 'Review queue', exact: true }).click();
    await page.getByText('No pending review items.', { exact: true }).waitFor();
  });
});
test('actual browser: API unavailable renders accessible error without leakage', async () => {
  await withPage(empty, true, async page => {
    await login(page);
    await page.getByRole('alert').waitFor();
    assert.match(await page.getByRole('alert').innerText(), /could not be reached/);
    assert.equal((await page.content()).includes(credential), false);
  });
});

test('actual browser: expired approval and explicit sensitive/purge confirmations', async () => {
  const data={...fixtures,actions:[
    {id:'11111111-0031-4000-8000-000000000005',kind:4,status:4,expiresAt:time,revision:1},
    {id:'11111111-0031-4000-8000-000000000006',kind:5,status:1,expiresAt:time,revision:1}
  ]};
  await withPage(data,false,async(page,context,server)=>{
    await login(page);
    await page.getByRole('button',{name:'Review queue',exact:true}).click();
    await page.getByRole('button',{name:'Inspect'}).first().click();
    await page.getByText('This review is expired; approval is unavailable.').waitFor();
    assert.equal(await page.getByRole('button',{name:'Approve locally'}).isDisabled(),true);
    await page.getByRole('button',{name:'Inspect'}).nth(1).click();
    await page.getByText('Approve only this protected reference and exact destination. No upload will occur.').waitFor();
    assert.equal(await page.getByRole('button',{name:'Approve locally'}).isDisabled(),true);
    await page.getByLabel('Approve only this protected reference and exact destination. No upload will occur.').check();
    await page.getByRole('button',{name:'Approve locally'}).click();
    await page.getByText('Review recorded locally. No message or document was sent.').waitFor();
    assert.deepEqual(server.mutations[0].body.approvedEvidence,{value:'11111111-0031-4000-8000-000000000009'});
    assert.equal(server.mutations[0].body.approvedDestination,'https://review.fixture.invalid/form');
    await page.getByRole('button',{name:'Profiles',exact:true}).click();
    await page.getByRole('button',{name:'Manage'}).click();
    const purge=page.getByRole('button',{name:'Permanently purge'});
    assert.equal(await purge.isDisabled(),true);
    await page.getByLabel('Type PURGE to confirm').fill('purge');
    assert.equal(await purge.isDisabled(),true);
    assert.equal(server.mutations.length,1);
    await page.getByLabel('Type PURGE to confirm').fill('PURGE');
    await purge.click();
    await page.getByText('Profile and linked history purged.').waitFor();
    assert.equal(server.mutations.length,2);
    assert.equal(server.mutations[1].body.confirmation,'PURGE');
    await page.getByRole('button',{name:'Maintenance',exact:true}).click();
    await page.getByText('Sanitized sharing preview').click();
    assert.equal((await page.locator('pre.preview').innerText()).includes(credential),false);
    assert.equal(await page.evaluate(()=>localStorage.length+sessionStorage.length),0);
  });
});
