export interface Counts {
  profiles: number; cases: number; openAttempts: number; claimedOnlyRemovals: number;
  verifiedRemovals: number; noRecord: number; pendingActions: number; recurringCases: number; discoveryRuns: number;
}
export interface Attempt {
  id: string; generation: number; status: number; outcome: number; verification: number;
  verificationCurrent: boolean; updatedAt: string;
}
export interface CaseRow {
  id: string; profileId: string; organization: string; lastSeenAt: string;
  recurrences: number; flag: number; latest: Attempt | null;
}
export interface ActionNotice {
  id: string; kind: number; status: number; expiresAt: string; revision: number;
}
export interface Overview {
  counts: Counts; cases: CaseRow[]; actions: ActionNotice[]; casesTruncated: boolean; actionsTruncated: boolean;
}
export interface CaseHistory {
  id: string; organization: string; attempts: Attempt[];
  history: { attemptId: string; revision: number; status: number; outcome: number; verification: number; updatedAt: string }[];
  truncated: boolean;
}
export interface Ops {
  databaseReachable: boolean; globallyPaused: boolean; dryRun: boolean; outboundEnabled: boolean;
  workers: { role: string; capability: string; observation: number }[];
}
export interface Maintenance {
  groups: { fingerprint: { organization: { value: string }; adapterKey: string; adapterVersion: string; category: number };
    occurrences: number; lastDay: string; knownIssue: string | null }[];
  truncated: boolean;
}
export class ApiError extends Error {
  constructor(public readonly status: number) { super('Local request failed'); }
}
export async function readApi<T>(path: string, token: string, signal?: AbortSignal): Promise<T> {
  if (!path.startsWith('/api/') || path.startsWith('//')) throw new ApiError(400);
  const response = await fetch(path, {
    headers: { Authorization: 'Bearer ' + token, Accept: 'application/json' },
    cache: 'no-store', credentials: 'omit', redirect: 'error', signal
  });
  if (!response.ok) throw new ApiError(response.status);
  return await response.json() as T;
}

export async function mutateApi<T>(path: string, token: string, method: 'POST'|'PUT'|'DELETE', data?: unknown, signal?: AbortSignal): Promise<T | null> {
  if (!path.startsWith('/api/') || path.startsWith('//')) throw new ApiError(400);
  const response = await fetch(path, {
    method, headers: { Authorization: 'Bearer ' + token, Accept: 'application/json', ...(data === undefined ? {} : { 'Content-Type': 'application/json' }) },
    body: data === undefined ? undefined : JSON.stringify(data), cache: 'no-store', credentials: 'omit', redirect: 'error', signal
  });
  if (!response.ok) throw new ApiError(response.status);
  return response.status === 204 ? null : await response.json() as T;
}
export async function exportProfile(id: string, token: string, signal?: AbortSignal): Promise<void> {
  const response = await fetch('/api/profiles/' + encodeURIComponent(id) + '/export', {
    method: 'POST', headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json' },
    body: JSON.stringify({ confirmed: true }), cache: 'no-store', credentials: 'omit', redirect: 'error', signal
  });
  if (!response.ok) throw new ApiError(response.status);
  const filename = response.headers.get('Content-Disposition')?.match(/privacypipe-export-[a-f0-9]{32}\.ppx/i)?.[0] ?? 'privacypipe-export.ppx';
  const url = URL.createObjectURL(await response.blob());
  const anchor = document.createElement('a'); anchor.href = url; anchor.download = filename; anchor.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
