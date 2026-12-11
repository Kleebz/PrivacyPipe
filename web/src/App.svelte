<script lang="ts">
  import { ApiError, readApi } from './api';
  import OperationalPanel from './OperationalPanel.svelte';
  import type { Overview, CaseHistory, Ops, Maintenance, Attempt } from './api';

  let enteredToken = $state('');
  let token = $state('');
  let overview = $state<Overview | null>(null);
  let ops = $state<Ops | null>(null);
  let maintenance = $state<Maintenance | null>(null);
  let history = $state<CaseHistory | null>(null);
  let loading = $state(false);
  let historyLoading = $state(false);
  let error = $state('');
  let historyError = $state('');
  let selected = $state('');
  let section = $state<'overview'|'cases'|'actions'|'maintenance'|'operations'|'profiles'|'schedules'|'notifications'|'audit'>('overview');
  let request: AbortController | undefined;
  let detailRequest: AbortController | undefined;

  const statusLabels = ['Unknown','Created','Policy checked','Prepared','Submitting','Awaiting response','Awaiting review','Follow-up due','Delivery unknown','Closed'];
  const outcomeLabels = ['Pending','Removed','Suppressed','No record','Refused','Unresolved','Cancelled'];
  const actionLabels = ['Unknown','Response review','Identity verification','Access restriction','Paperwork','Sensitive document','Agent review'];
  const actionState = ['Unknown','Pending','Approved','Rejected','Expired','Consumed'];
  const recurrences = ['No recurrence','Increased monitoring','Repeated recurrence','Escalation review'];
  const failureLabels = ['Unknown','Transient','Known unsupported','Access restricted','Changed procedure','Unknown'];
  const sections = [
    ['overview','Overview'], ['cases','Cases'], ['actions','Review queue'], ['profiles','Profiles'], ['schedules','Schedules'], ['notifications','Notifications'], ['maintenance','Maintenance'], ['operations','Operations'], ['audit','Audit']
  ] as const;
  const formatDate = (value: string) => {
    const d = new Date(value);
    return isNaN(d.valueOf()) ? 'Not available' : new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' }).format(d);
  };
  function outcome(a: Attempt | null) {
    if (!a) return 'No attempt';
    if (a.outcome === 1) return a.verificationCurrent && a.verification === 1 ? 'Verified removal' : 'Reported removal';
    return a.outcome === 0 ? statusLabels[a.status] ?? 'Unknown' : outcomeLabels[a.outcome] ?? 'Unknown';
  }
  function clearSession() {
    request?.abort(); detailRequest?.abort(); token = ''; enteredToken = ''; overview = null; ops = null;
    maintenance = null; history = null; selected = ''; historyError = ''; loading = false; historyLoading = false;
    section = 'overview';
  }
  async function refresh() {
    if (!token) return;
    request?.abort();
    const controller = new AbortController(); request = controller;
    const credential = token;
    loading = true; error = '';
    try {
      const [data, health, report] = await Promise.all([
        readApi<Overview>('/api/dashboard', credential, controller.signal),
        readApi<Ops>('/api/ops', credential, controller.signal),
        readApi<Maintenance>('/api/maintenance?days=30', credential, controller.signal)
      ]);
      if (request === controller && token === credential) { overview = data; ops = health; maintenance = report; detailRequest?.abort(); selected = ''; history = null; historyError = ''; }
    } catch (e) {
      if (controller.signal.aborted) return;
      if (e instanceof ApiError && (e.status === 401 || e.status === 403)) {
        clearSession(); error = 'Operator authorization was not accepted. Check your local credential.';
      } else { error = 'The local API could not be reached. Try again.'; }
    } finally { if (request === controller) loading = false; }
  }
  function connect(event: SubmitEvent) {
    event.preventDefault();
    if (!enteredToken.trim()) return;
    token = enteredToken.trim();
    enteredToken = '';
    void refresh();
  }
  async function inspectCase(id: string) {
    if (!token || !/^[0-9a-f-]{36}$/i.test(id)) return;
    detailRequest?.abort(); const controller = new AbortController(); detailRequest = controller;
    selected = id; history = null; historyLoading = true; historyError = '';
    try { const value = await readApi<CaseHistory>('/api/dashboard/cases/' + id, token, controller.signal);
      if (!controller.signal.aborted) history = value;
    } catch (e) {
      if (!controller.signal.aborted) {
        if (e instanceof ApiError && (e.status === 401 || e.status === 403)) { clearSession(); error = 'Operator authorization was not accepted.'; }
        else historyError = 'This case is unavailable. Refresh the dashboard.';
      }
    } finally { if (detailRequest === controller) historyLoading = false; }
  }
</script>

<div class="app-shell">
  <header class="top">
    <div class="brand"><div class="logo" aria-hidden="true"><span></span><span></span><span></span></div>
      <div><strong>PrivacyPipe</strong><small>Local privacy workspace</small></div></div>
    <div class="header-right"><span class="mode"><span class="dot"></span> DRY RUN · LOCAL</span>
      {#if token}<button class="subtle" onclick={() => { clearSession(); error = ''; }}>Sign out</button>{/if}
    </div>
  </header>

  {#if !token}
    <main class="login-area">
      <div class="login-card">
        <span class="eyebrow">PRIVATE WORKSPACE</span>
        <h1>Privacy, on your terms.</h1>
        <p>Connect to your local PrivacyPipe API to review fictional discovery, removal and monitoring activity.</p>
        <form onsubmit={connect}>
          <label for="credential">Local operator credential</label>
          <input id="credential" type="password" bind:value={enteredToken} autocomplete="off" spellcheck="false" required placeholder="Enter the operator token" />
          <p class="help">Your credential stays in this tab's memory and is never saved by the dashboard.</p>
          <button class="primary" type="submit">Open dashboard <span aria-hidden="true">→</span></button>
        </form>
        {#if error}<p class="error" role="alert">{error}</p>{/if}
        <div class="notice">Live contacts, uploads and external providers are disabled.</div>
      </div>
    </main>
  {:else}
    <div class="workspace">
      <nav aria-label="Dashboard sections" class="sidebar">
        <span class="eyebrow nav-title">WORKSPACE</span>
        {#each sections as s}
          <button class:active={section === s[0]} aria-current={section === s[0] ? 'page' : undefined} onclick={() => section = s[0]}>{s[1]}</button>
        {/each}
        <div class="sidebar-foot"><span class="dot"></span> Local-only<br/><small>Local operator controls</small></div>
      </nav>
      <main class="main">
        <div class="page-head">
          <div><span class="eyebrow">PRIVACY MANAGEMENT</span><h1>{sections.find(s => s[0] === section)?.[1]}</h1><p>Fictional activity · no external requests</p></div>
          <button class="secondary" onclick={refresh} disabled={loading}>{loading ? 'Refreshing…' : 'Refresh'}</button>
        </div>
        {#if loading && !overview}<div class="panel" role="status">Loading local dashboard…</div>{/if}
        {#if error}<div class="error" role="alert">{error}</div>{/if}
        {#if overview}
          {#if section === 'overview'}
            <div class="metrics">
              <div class="metric"><span>Active profiles</span><strong>{overview.counts.profiles}</strong><small>Authorized locally</small></div>
              <div class="metric"><span>Open attempts</span><strong>{overview.counts.openAttempts}</strong><small>Across {overview.counts.cases} cases</small></div>
              <div class="metric positive"><span>Verified removals</span><strong>{overview.counts.verifiedRemovals}</strong><small>Current absence evidence</small></div>
              <div class="metric warning"><span>Reported only</span><strong>{overview.counts.claimedOnlyRemovals}</strong><small>Not independently verified</small></div>
            </div>
            <div class="split">
              <section class="panel"><h2>Pipeline activity</h2><dl class="stats"><div><dt>Discovery runs</dt><dd>{overview.counts.discoveryRuns}</dd></div><div><dt>No-record outcomes</dt><dd>{overview.counts.noRecord}</dd></div><div><dt>Recurring cases</dt><dd>{overview.counts.recurringCases}</dd></div><div><dt>Pending actions</dt><dd>{overview.counts.pendingActions}</dd></div></dl><p class="help">No record is distinct from a verified removal.</p></section>
              <section class="panel"><h2>Review queue</h2>{#if overview.actions.length === 0}<p class="empty">No pending review items.</p>{:else}<ul class="items">{#each overview.actions.slice(0, 5) as action}<li><strong>{actionLabels[action.kind] ?? 'Review'}</strong><span>{actionState[action.status] ?? 'Unknown'} · {formatDate(action.expiresAt)}</span></li>{/each}</ul>{/if}<button class="text-button" onclick={() => section = 'actions'}>View review queue →</button></section>
            </div>
            <section class="panel"><div class="panel-head"><h2>Recent cases</h2><button class="text-button" onclick={() => section = 'cases'}>View all cases →</button></div>{#if overview.cases.length === 0}<p class="empty">No cases yet. Discovery activity will appear here.</p>{:else}<ul class="items">{#each overview.cases.slice(0, 4) as row}<li><strong>{row.organization}</strong><span>{outcome(row.latest)}</span></li>{/each}</ul>{/if}</section>
          {:else if section === 'cases'}
            <section class="panel"><h2>Cases and recurrence</h2>
              {#if overview.cases.length === 0}<p class="empty">No cases yet.</p>{:else}
                <div class="table-wrap"><table><thead><tr><th>Broker</th><th>Latest attempt</th><th>Recurrence</th><th>Last observed</th></tr></thead><tbody>
                  {#each overview.cases as row}<tr class:selected={row.id === selected}><td><button class="text-button case-button" onclick={() => inspectCase(row.id)}>{row.organization}</button></td><td><span class="pill">{outcome(row.latest)}</span></td><td>{row.recurrences} · {recurrences[row.flag] ?? 'Unknown'}</td><td>{formatDate(row.lastSeenAt)}</td></tr>{/each}
                </tbody></table></div>
              {/if}
              {#if overview.casesTruncated}<p class="help">Showing the most recent 100 cases; totals include all authorized cases.</p>{/if}
            </section>
            <section class="panel"><h2>Attempt history</h2>{#if historyLoading}<p role="status">Loading attempt history…</p>{:else if historyError}<p role="alert" class="error">{historyError}</p>{:else if history}
              <h3>{history.organization}</h3><ul class="items">{#each history.attempts as a}<li><strong>Attempt {a.generation}</strong><span>{outcome(a)} · {formatDate(a.updatedAt)}</span></li>{/each}</ul>
              <h3>State changes</h3><ul class="items">{#each history.history as change}<li><strong>{statusLabels[change.status] ?? 'Unknown'}</strong><span>{formatDate(change.updatedAt)} · revision {change.revision}</span></li>{/each}</ul>
              {#if history.truncated}<p class="help">Recent history only.</p>{/if}
            {:else}<p class="empty">Select a case to inspect its attempt history.</p>{/if}</section>
          {:else if ['actions','profiles','schedules','notifications','audit'].includes(section)}
            {#key section}<OperationalPanel {section} {token} notices={overview.actions} {ops} changed={refresh} denied={()=>{clearSession();error='Operator authorization was not accepted.';}}/>{/key}
          {:else if section === 'maintenance'}
            <section class="panel"><h2>Adapter maintenance · 30 days</h2>{#if !maintenance?.groups.length}<p class="empty">No maintenance issues in this period.</p>{:else}<ul class="items">{#each maintenance.groups as g}<li><div><strong>{g.fingerprint.organization.value}</strong><span>{g.fingerprint.adapterKey} v{g.fingerprint.adapterVersion} · {failureLabels[g.fingerprint.category] ?? 'Unknown'}</span></div><span class="pill">{g.occurrences} occurrences</span></li>{/each}</ul>{/if}<details><summary>Sanitized sharing preview</summary><pre class="preview">{JSON.stringify(maintenance,null,2)}</pre></details><p class="help">Aggregated diagnostics only; no automatic repairs or public reporting.</p></section>
          {:else}
            <section class="panel"><h2>System status</h2><dl class="stats"><div><dt>Application database</dt><dd>{ops?.databaseReachable ? 'Reachable' : 'Not observed'}</dd></div><div><dt>Global policy</dt><dd>{ops?.globallyPaused ? 'Paused' : 'Ready for simulation'}</dd></div><div><dt>External outbound</dt><dd>Disabled</dd></div></dl></section>
            <section class="panel"><h2>Worker capabilities</h2><ul class="items">{#each ops?.workers ?? [] as worker}<li><div><strong>{worker.role}</strong><span>{worker.capability}</span></div><span class="pill">{worker.observation === 2 ? 'Disabled' : 'Not observed'}</span></li>{/each}</ul><p class="help">Not observed means a worker may be offline. Check the local worker status separately.</p></section>
            <OperationalPanel section="operations" {token} notices={overview.actions} {ops} changed={refresh} denied={()=>{clearSession();error='Operator authorization was not accepted.';}}/>
          {/if}
        {/if}
      </main>
    </div>
  {/if}
</div>
