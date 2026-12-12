import { useCallback, useEffect, useState } from 'react';
import { api, createQueueHubConnection } from '../api';
import type { QueueTicket } from '../types';
import { formatTime, reasonLabel } from '../utils/labels';

export function TvDisplay({ onNavigate }: { onNavigate: (path: string) => void }) {
  const [tickets, setTickets] = useState<QueueTicket[]>([]);

  const load = useCallback(async () => {
    try {
      const res = await api.getQueue('today');
      setTickets(res.tickets);
    } catch {
      // ignore
    }
  }, []);

  useEffect(() => {
    load();
    const conn = createQueueHubConnection();
    conn.on('QueueUpdated', load);
    conn.start()
      .then(() => conn.invoke('JoinTiPanel'))
      .catch(() => {});
    const timer = window.setInterval(load, 15000);
    return () => {
      window.clearInterval(timer);
      conn.stop().catch(() => {});
    };
  }, [load]);

  const inService = tickets.filter((t) => t.status === 'EmAtendimento');
  const waiting = tickets
    .filter((t) => t.status === 'Aguardando')
    .sort((a, b) => a.ticketNumber - b.ticketNumber);

  return (
    <div className="tv-screen">
      <div className="tv-panel stack-md" style={{ justifyContent: 'space-between' }}>
        <div>
          <div className="row-wrap" style={{ justifyContent: 'space-between' }}>
            <span style={{ fontSize: '1.1rem', fontWeight: 700, color: '#94a3b8', textTransform: 'uppercase' }}>
              Em atendimento agora
            </span>
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              onClick={() => onNavigate('/ti')}
            >
              Voltar ao Painel TI
            </button>
          </div>

          {inService.length === 0 ? (
            <div style={{ marginTop: '3rem', color: '#94a3b8', fontSize: '1.35rem' }}>
              Nenhuma senha chamada no momento.
            </div>
          ) : (
            <div className="stack-md" style={{ marginTop: '2rem' }}>
              {inService.map((t) => (
                <div key={t.id} style={{ padding: '1.25rem', borderRadius: 14, background: '#0f172a' }}>
                  <div className="tv-call-code">{t.ticketCode}</div>
                  <div style={{ fontSize: '1.9rem', fontWeight: 800, marginTop: '0.5rem' }}>{t.employeeName}</div>
                  <div style={{ color: '#94a3b8', fontSize: '1.1rem' }}>{reasonLabel(t.reason)}</div>
                </div>
              ))}
            </div>
          )}
        </div>
        <div style={{ color: '#64748b', fontSize: '0.9rem' }}>Infotec Consultoria e Planejamento — TI</div>
      </div>

      <div className="tv-panel stack-md">
        <div style={{ fontSize: '1.1rem', fontWeight: 700, color: '#94a3b8', textTransform: 'uppercase' }}>
          Próximos na fila ({waiting.length})
        </div>
        {waiting.length === 0 ? (
          <div style={{ color: '#94a3b8' }}>Fila vazia no momento.</div>
        ) : (
          <div className="stack-sm">
            {waiting.slice(0, 8).map((t) => (
              <div
                key={t.id}
                className="row-wrap"
                style={{
                  justifyContent: 'space-between',
                  padding: '0.9rem 1rem',
                  borderRadius: 12,
                  background: '#0f172a'
                }}
              >
                <div className="row-wrap" style={{ gap: '0.9rem' }}>
                  <span style={{ fontSize: '1.5rem', fontWeight: 800, color: '#fbbf24' }}>{t.ticketCode}</span>
                  <div>
                    <div style={{ fontWeight: 700, fontSize: '1.1rem' }}>{t.employeeName}</div>
                    <div style={{ color: '#94a3b8', fontSize: '0.88rem' }}>{reasonLabel(t.reason)}</div>
                  </div>
                </div>
                <span style={{ color: '#94a3b8' }}>{formatTime(t.createdAt)}</span>
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}
