<script lang="ts">
  import { onMount } from 'svelte';
  import { ApiError, readApi, mutateApi, exportProfile } from './api';
  import type { ActionNotice, Ops } from './api';

  type Profile = { id: string; kind: number; scope: number; status: number; version: string; updatedAt: string };
  type Schedule = { profile:{value:string};site:{value:string};nextDueAt:string;minimumScanDays:number;paused:boolean };
  type Pref = { enabled:boolean;fixtureRecipient:string|null;timeZoneId:string;dailyAt:string;weeklyDay:number };
  type Detail = { notice: ActionNotice; evidence:{value:string}|null; destination:string };
  type Details = {fullName:string;email?:string|null;phone?:string|null;aliases?:string[];addresses?:unknown[]};
  let { section, token, notices, ops, changed, denied }:
    { section:string;token:string;notices:ActionNotice[];ops:Ops|null;changed:()=>void;denied:()=>void } = $props();
  let profiles = $state<Profile[]>([]);
  let schedules = $state<Schedule[]>([]);
  let sites = $state<{site:string;organization:string}[]>([]);
  let audit = $state<{operation:string;outcome:string;at:string}[]>([]);
  let pref = $state<Pref>({enabled:false,fixtureRecipient:null,timeZoneId:'UTC',dailyAt:'09:00:00',weeklyDay:1});
  let purgeAvailable = $state(false);
  let selected = $state<Profile|null>(null);
  let editing = $state(false);
  let details = $state<Details>({fullName:'',email:'',phone:''});
  let createAuth = $state(false);
  let confirmation = $state('');
  let exportConfirm = $state(false);
  let revokeConfirm = $state(false);
  let notice = $state<Detail|null>(null);
  let sensitiveConfirm = $state(false);
  let draft = $state<string|null>(null);
  let scheduleProfile = $state('');
  let scheduleSite = $state('');
  let minimumDays = $state(30);
  let status = $state('');
  let error = $state('');
  let busy = $state(false);
  const controller = new AbortController();
  const kindLabels = ['Unknown','Response review','Identity verification','Access restriction','Paperwork','Sensitive document','Agent review'];
  const stateLabels = ['Unknown','Pending','Approved','Rejected','Expired','Consumed'];
  const date = (value:string) => new Date(value).toLocaleString();
  const short = (id:string) => 'Profile · ' + id.slice(0,8);
  function handle(e:unknown) {
    if (controller.signal.aborted) return;
    if (e instanceof ApiError && (e.status===401 || e.status===403)) denied();
    else error = e instanceof ApiError && e.status===409 ? 'The request conflicted or is unavailable. Refresh and review the latest state.' : 'The local request was not completed.';
  }
  async function act(action:()=>Promise<void>, message:string) {
    busy=true;error='';status='';
    try { await action(); if (!controller.signal.aborted) { status=message; changed(); await load(); } }
    catch(e){handle(e)} finally { busy=false; }
  }
  async function load(){
    try {
      if(section==='profiles') [profiles,purgeAvailable]=await Promise.all([
        readApi<Profile[]>('/api/profiles?limit=100',token,controller.signal),
        readApi<{available:boolean}>('/api/profiles/purge-capability',token,controller.signal).then(x=>x.available)
      ]);
      if(section==='schedules') [profiles,schedules,sites]=await Promise.all([
        readApi<Profile[]>('/api/profiles?limit=100',token,controller.signal),
        readApi<Schedule[]>('/api/schedules',token,controller.signal),
        readApi<{site:string;organization:string}[]>('/api/schedules/sites',token,controller.signal)
      ]);
      if(section==='notifications') pref=await readApi<Pref>('/api/notifications/settings',token,controller.signal);
      if(section==='audit') audit=await readApi('/api/audit',token,controller.signal);
    } catch(e){handle(e)}
  }
  onMount(()=>{void load(); return ()=>controller.abort()});
  async function openReview(id:string){
    error='';notice=null;sensitiveConfirm=false;draft=null;
    try { notice=await readApi<Detail>('/api/pending-actions/'+id,token,controller.signal); }catch(e){handle(e)}
  }
  async function resolve(decision:number){
    if(!notice || notice.notice.status!==1 || (decision===1 && notice.notice.kind===5 && !sensitiveConfirm))return;
    const current=notice;
    await act(async()=>{
      await mutateApi('/api/pending-actions/'+current.notice.id+'/resolve',token,'POST',{
        revision:current.notice.revision,decision,
        ...(decision===1 && current.notice.kind===5 ? {approvedEvidence:current.evidence,approvedDestination:current.destination}:{})
      },controller.signal); notice=null;sensitiveConfirm=false;draft=null;
    },'Review recorded locally. No message or document was sent.');
  }
  async function loadDraft(){
    if(!notice)return;
    try{draft=(await readApi<{preview:string}>('/api/pending-actions/'+notice.notice.id+'/draft',token,controller.signal)).preview;}catch(e){handle(e)}
  }
  function choose(p:Profile){ selected=p; editing=false; details={fullName:'',email:'',phone:''}; confirmation=''; exportConfirm=false;revokeConfirm=false;createAuth=false; }
  function startCreate(){ selected=null; editing=true;details={fullName:'',email:'',phone:''};createAuth=false; }
  async function startEdit(){
    if(!selected)return;
    try{ const result=await readApi<{details:Details}>('/api/profiles/'+selected.id,token,controller.signal); details=result.details;editing=true; }catch(e){handle(e)}
  }
  async function saveProfile(event:SubmitEvent){
    event.preventDefault();
    if(!editing || (!selected&&!createAuth))return;
    const current=selected;
    const payload={...details,email:details.email?.trim()||null,phone:details.phone?.trim()||null};
    await act(async()=>{
      if(current) await mutateApi('/api/profiles/'+current.id,token,'PUT',{version:current.version,details:payload},controller.signal);
      else await mutateApi('/api/profiles',token,'POST',{kind:1,scope:7,authorizationConfirmed:createAuth,details:payload},controller.signal);
      selected=null; editing=false; details={fullName:'',email:'',phone:''};createAuth=false;
    },'Profile saved locally.');
  }
</script>

{#if error}<p class="error" role="alert">{error}</p>{/if}
{#if status}<p class="success" role="status">{status}</p>{/if}
{#if section==='actions'}
  <section class="panel"><h2>Human review</h2>
    {#if notices.length===0}<p class="empty">No pending review items.</p>{:else}
      <ul class="items">{#each notices as item}<li><div><strong>{kindLabels[item.kind]??'Review'}</strong><span>{stateLabels[item.status]??'Unknown'} · expires {date(item.expiresAt)}</span></div><button class="secondary" onclick={()=>openReview(item.id)}>Inspect</button></li>{/each}</ul>
    {/if}
    {#if notice}
      <div class="control-box"><h3>{kindLabels[notice.notice.kind]} review</h3><p>Reviewed fictional destination: <strong>{notice.destination}</strong></p>
      {#if notice.notice.status!==1}<p class="error" role="status">This review is {stateLabels[notice.notice.status]?.toLowerCase()}; approval is unavailable.</p>{/if}
      {#if notice.notice.kind===4 || notice.notice.kind===5}<button class="secondary" onclick={loadDraft}>View redacted draft</button>{/if}
      {#if draft}<p class="preview">{draft}</p>{/if}
      {#if notice.notice.kind===5 && notice.notice.status===1}<label class="check"><input type="checkbox" bind:checked={sensitiveConfirm}/>Approve only this protected reference and exact destination. No upload will occur.</label>{/if}
      <div class="button-row"><button class="primary compact" disabled={busy||notice.notice.status!==1||(notice.notice.kind===5&&!sensitiveConfirm)} onclick={()=>resolve(1)}>Approve locally</button><button class="secondary" disabled={busy||notice.notice.status!==1} onclick={()=>resolve(2)}>Reject</button></div></div>
    {/if}
  </section>
{:else if section==='profiles'}
  <section class="panel"><div class="panel-head"><h2>Authorized profiles</h2><button class="secondary" onclick={startCreate}>New fictional profile</button></div>
    {#if profiles.length===0}<p class="empty">No profiles yet.</p>{:else}<ul class="items">{#each profiles as p}<li><div><strong>{short(p.id)}</strong><span>{p.status===1?'Authorized':'Revoked'} · {date(p.updatedAt)}</span></div><button class="secondary" onclick={()=>choose(p)}>Manage</button></li>{/each}</ul>{/if}
    {#if selected&&!editing}<div class="control-box"><h3>{short(selected.id)}</h3>
      {#if selected.status===1}<button class="secondary" onclick={startEdit}>Edit protected details</button>
      <label class="check"><input type="checkbox" bind:checked={exportConfirm}/>Prepare encrypted export of this profile</label>
      <button class="secondary" disabled={!exportConfirm||busy} onclick={()=>act(()=>exportProfile(selected!.id,token,controller.signal),'Encrypted export prepared.')}>Download encrypted export</button>
      <label class="check"><input type="checkbox" bind:checked={revokeConfirm}/>Revoke this profile's authorization</label>
      <button class="secondary" disabled={!revokeConfirm||busy} onclick={()=>act(async()=>{await mutateApi('/api/profiles/'+selected!.id,token,'DELETE',undefined,controller.signal);selected=null;},'Authorization revoked.')}>Revoke authorization</button>{/if}
      <div class="danger-zone"><h3>Permanent purge</h3><p>Deletes this profile and its linked history. Independent deletion markers prevent stale backups from restoring it. This cannot be undone.</p>
        {#if !purgeAvailable}<p class="help">Purge is unavailable until an independent protected deletion manifest is configured.</p>{:else}<label for="purge-confirm">Type PURGE to confirm</label><input id="purge-confirm" bind:value={confirmation} autocomplete="off"/><button class="danger" disabled={confirmation!=='PURGE'||busy} onclick={()=>act(async()=>{await mutateApi('/api/profiles/'+selected!.id+'/purge',token,'POST',{version:selected!.version,confirmation},controller.signal);selected=null;confirmation='';},'Profile and linked history purged.')}>Permanently purge</button>{/if}
      </div></div>
    {/if}
    {#if editing}<form class="control-box" onsubmit={saveProfile}><h3>{selected?'Edit protected details':'New fictional profile'}</h3>
      <label for="profile-name">Name</label><input id="profile-name" bind:value={details.fullName} required maxlength="200"/>
      <label for="profile-email">Email (optional)</label><input id="profile-email" type="email" bind:value={details.email} autocomplete="off"/>
      <label for="profile-phone">Phone (optional)</label><input id="profile-phone" bind:value={details.phone} autocomplete="off"/>
      {#if !selected}<label class="check"><input type="checkbox" bind:checked={createAuth}/>I confirm authorization for this fictional self profile (discovery, removal and monitoring).</label>{/if}
      <div class="button-row"><button type="submit" class="primary compact" disabled={busy||(!selected&&!createAuth)}>Save profile</button><button type="button" class="secondary" onclick={()=>{editing=false;details={fullName:'',email:'',phone:''};}}>Cancel</button></div></form>{/if}
  </section>
{:else if section==='schedules'}
  <section class="panel"><h2>Local scan schedules</h2>
    {#if schedules.length===0}<p class="empty">No configured scan schedules.</p>{:else}<ul class="items">{#each schedules as s}<li><div><strong>{s.site.value}</strong><span>{short(s.profile.value)} · {s.paused?'Paused':date(s.nextDueAt)} · minimum {s.minimumScanDays} days</span></div><button class="secondary" disabled={busy} onclick={()=>act(async()=>{await mutateApi('/api/schedules/'+s.profile.value+'/'+encodeURIComponent(s.site.value)+'/pause',token,'POST',{paused:!s.paused},controller.signal);},'Schedule updated.')}>{s.paused?'Resume':'Pause'}</button></li>{/each}</ul>{/if}
    <form class="control-box" onsubmit={(e)=>{e.preventDefault();void act(async()=>{await mutateApi('/api/schedules',token,'POST',{profileId:scheduleProfile,site:scheduleSite,minimumDays},controller.signal);},'Local fixture schedule registered.');}}>
      <h3>Register reviewed fixture</h3><label for="schedule-profile">Profile</label><select id="schedule-profile" bind:value={scheduleProfile} required><option value="">Select authorized profile</option>{#each profiles.filter(p=>p.status===1&&(p.scope&5)===5) as p}<option value={p.id}>{short(p.id)}</option>{/each}</select>
      <label for="schedule-site">Reviewed fixture site</label><select id="schedule-site" bind:value={scheduleSite} required><option value="">Select reviewed site</option>{#each sites as s}<option value={s.site}>{s.site}</option>{/each}</select>
      <label for="minimum-days">Minimum interval (days)</label><input id="minimum-days" type="number" min="1" max="365" bind:value={minimumDays} required/><button class="primary compact" disabled={busy||!scheduleProfile||!scheduleSite}>Register local schedule</button><p class="help">No external polling is activated.</p></form>
  </section>
{:else if section==='notifications'}
  <section class="panel"><h2>Notification preferences</h2><form class="control-box" onsubmit={(e)=>{e.preventDefault();void act(async()=>{await mutateApi('/api/notifications/settings',token,'POST',{...pref,fixtureRecipient:pref.fixtureRecipient?.trim()||null},controller.signal);},'Fixture preferences saved.');}}>
    <label class="check"><input type="checkbox" bind:checked={pref.enabled}/>Enable fictional aggregate digests</label>
    <label for="fixture-recipient">Fictional recipient (.invalid only)</label><input id="fixture-recipient" type="email" bind:value={pref.fixtureRecipient} placeholder="digest@operator.fixture.invalid"/>
    <label for="timezone">IANA time zone</label><input id="timezone" bind:value={pref.timeZoneId} required/>
    <label for="daily-time">Daily time</label><input id="daily-time" type="time" step="1" bind:value={pref.dailyAt} required/>
    <label for="weekly-day">Weekly day</label><select id="weekly-day" bind:value={pref.weeklyDay}>{#each ['Sunday','Monday','Tuesday','Wednesday','Thursday','Friday','Saturday'] as label,index}<option value={index}>{label}</option>{/each}</select>
    <button class="primary compact" disabled={busy}>Save preferences</button><p class="help">No real email is sent.</p></form></section>
{:else if section==='audit'}
  <section class="panel"><h2>Recent audit entries</h2>{#if !audit.length}<p class="empty">No audit activity.</p>{:else}<ul class="items">{#each audit as item}<li><div><strong>{item.operation}</strong><span>{date(item.at)}</span></div><span class="pill">{item.outcome}</span></li>{/each}</ul>{/if}</section>
{:else if section==='operations'}
  <section class="panel"><h2>Policy controls</h2><p>{ops?.globallyPaused?'Synthetic activity is paused.':'Synthetic activity is not globally paused.'}</p><button class="secondary" disabled={busy||!ops} onclick={()=>act(async()=>{await mutateApi('/api/ops/pause',token,'POST',{paused:!ops?.globallyPaused},controller.signal);},'Global pause updated.')}>{ops?.globallyPaused?'Resume local simulation':'Pause local simulation'}</button><p class="help">External dispatch remains disabled.</p></section>
{/if}
