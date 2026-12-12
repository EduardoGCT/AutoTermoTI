import * as signalR from '@microsoft/signalr';
import type {
  AppSettings,
  CreateQueueTicketPayload,
  GenerateTermsPayload,
  NetworkInfo,
  PrintJob,
  QueueStatus,
  QueueSummaryResponse,
  QueueTicket,
  UpdateQueueTicketPayload
} from './types';

async function requestJson<T>(url: string, options?: RequestInit): Promise<T> {
  const res = await fetch(url, {
    headers: {
      'Content-Type': 'application/json',
      ...(options?.headers ?? {})
    },
    ...options
  });

  if (!res.ok) {
    let message = `Erro ${res.status}`;
    try {
      const body = await res.json();
      if (body?.error) message = body.error;
    } catch {
      // Ignore parse errors
    }
    throw new Error(message);
  }

  if (res.status === 204) {
    return undefined as T;
  }

  return res.json() as Promise<T>;
}

export const api = {
  getQueue: (scope: 'today' | 'all' = 'today') =>
    requestJson<QueueSummaryResponse>(`/api/queue?scope=${scope}`),

  getTicket: (id: string) =>
    requestJson<QueueTicket>(`/api/queue/${encodeURIComponent(id)}`),

  createTicket: (payload: CreateQueueTicketPayload) =>
    requestJson<QueueTicket>('/api/queue', {
      method: 'POST',
      body: JSON.stringify(payload)
    }),

  updateTicket: (id: string, payload: UpdateQueueTicketPayload) =>
    requestJson<QueueTicket>(`/api/queue/${encodeURIComponent(id)}`, {
      method: 'PUT',
      body: JSON.stringify(payload)
    }),

  updateStatus: (id: string, status: QueueStatus) =>
    requestJson<QueueTicket>(`/api/queue/${encodeURIComponent(id)}/status`, {
      method: 'PATCH',
      body: JSON.stringify({ status })
    }),

  callNext: () =>
    requestJson<QueueTicket | undefined>('/api/queue/call-next', {
      method: 'POST'
    }),

  generateTerms: (id: string, payload: GenerateTermsPayload) =>
    requestJson<QueueTicket>(`/api/queue/${encodeURIComponent(id)}/terms`, {
      method: 'POST',
      body: JSON.stringify(payload)
    }),

  reprintTerm: (termId: string) =>
    requestJson<PrintJob>(`/api/terms/${encodeURIComponent(termId)}/reprint`, {
      method: 'POST'
    }),

  getPrintJobs: (limit = 60) =>
    requestJson<PrintJob[]>(`/api/print-jobs?limit=${limit}`),

  retryPrintJob: (jobId: string) =>
    requestJson<PrintJob>(`/api/print-jobs/${encodeURIComponent(jobId)}/retry`, {
      method: 'POST'
    }),

  getSettings: () =>
    requestJson<AppSettings>('/api/settings'),

  updateSettings: (settings: AppSettings) =>
    requestJson<AppSettings>('/api/settings', {
      method: 'PUT',
      body: JSON.stringify(settings)
    }),

  getNetworkInfo: () =>
    requestJson<NetworkInfo>('/api/settings/network-info')
};

export function createQueueHubConnection(): signalR.HubConnection {
  return new signalR.HubConnectionBuilder()
    .withUrl('/hubs/queue')
    .withAutomaticReconnect([0, 2000, 5000, 10000])
    .configureLogging(signalR.LogLevel.Warning)
    .build();
}
