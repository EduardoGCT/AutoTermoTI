import { useCallback, useEffect, useMemo, useState } from 'react';
import {
  BellRing,
  CheckCircle2,
  Edit3,
  FileText,
  Monitor,
  Printer,
  QrCode,
  RefreshCw,
  Settings,
  Wifi,
  WifiOff
} from 'lucide-react';
import { api, createQueueHubConnection } from '../api';
import { QrCodeDialog, SettingsDialog } from '../components/QrAndSettingsDialogs';
import { TicketDetailModal } from '../components/TicketDetailModal';
import type { AppSettings, PrintJob, QueueSummaryResponse, QueueTicket } from '../types';
import {
  formatTime,
  printStatusBadgeClass,
  printStatusLabel,
  reasonLabel,
  statusBadgeClass,
  statusLabel,
  termTypeLabel
} from '../utils/labels';

export function TiDashboard({ onNavigate }: { onNavigate: (path: string) => void }) {
  const [scope, setScope] = useState<'today' | 'all'>('today');
  const [filterMode, setFilterMode] = useState<'active' | 'all'>('active');
  const [search, setSearch] = useState('');
  const [activeTab, setActiveTab] = useState<'queue' | 'print'>('queue');

  const [summary, setSummary] = useState<QueueSummaryResponse>({
    waitingCount: 0,
    inServiceCount: 0,
    completedTodayCount: 0,
    pendingPrintJobsCount: 0,
    tickets: []
  });
  const [printJobs, setPrintJobs] = useState<PrintJob[]>([]);
  const [settings, setSettings] = useState<AppSettings | null>(null);

  const [selectedTicket, setSelectedTicket] = useState<QueueTicket | null>(null);
  const [showQr, setShowQr] = useState(false);
  const [showSettings, setShowSettings] = useState(false);
  const [connected, setConnected] = useState(false);
  const [busyId, setBusyId] = useState<string | null>(null);

  const refreshAll = useCallback(async () => {
    try {
      const [q, jobs, cfg] = await Promise.all([
        api.getQueue(scope),
        api.getPrintJobs(80),
        api.getSettings()
      ]);
      setSummary(q);
      setPrintJobs(jobs);
      setSettings(cfg);

      setSelectedTicket((current) => {
        if (!current) return null;
        return q.tickets.find((t) => t.id === current.id) ?? current;
      });
    } catch {
      // Handled silently; polling/SignalR will retry
    }
  }, [scope]);

  useEffect(() => {
    refreshAll();
  }, [refreshAll]);

  useEffect(() => {
    const conn = createQueueHubConnection();
    conn.on('QueueUpdated', () => refreshAll());
    conn.on('PrintJobsUpdated', () => refreshAll());
    conn.on('SettingsUpdated', (updated: AppSettings) => setSettings(updated));
    conn.onreconnected(() => {
      setConnected(true);
      refreshAll();
    });
    conn.onreconnecting(() => setConnected(false));
    conn.onclose(() => setConnected(false));

    conn.start()
      .then(() => {
        setConnected(true);
        return conn.invoke('JoinTiPanel');
      })
      .catch(() => setConnected(false));

    return () => {
      conn.stop().catch(() => {});
    };
  }, [refreshAll]);

  const filteredTickets = useMemo(() => {
    const term = search.trim().toLowerCase();
    return summary.tickets.filter((t) => {
      if (filterMode === 'active' && (t.status === 'Concluido' || t.status === 'Cancelado')) {
        return false;
      }
      if (!term) return true;
      return (
        t.employeeName.toLowerCase().includes(term) ||
        t.ticketCode.toLowerCase().includes(term) ||
        t.project.toLowerCase().includes(term) ||
        t.role.toLowerCase().includes(term) ||
        t.primaryEquipment.numeroSerie.toLowerCase().includes(term) ||
        t.primaryEquipment.patrimonio.toLowerCase().includes(term)
      );
    });
  }, [summary.tickets, filterMode, search]);

  const handleCallNext = async () => {
    setBusyId('call-next');
    try {
      const next = await api.callNext();
      await refreshAll();
      if (next) setSelectedTicket(next);
    } finally {
      setBusyId(null);
    }
  };

  const handleQuickStatus = async (ticket: QueueTicket, status: QueueTicket['status']) => {
    setBusyId(ticket.id);
    try {
      await api.updateStatus(ticket.id, status);
      await refreshAll();
    } finally {
      setBusyId(null);
    }
  };

  const handleRetryJob = async (jobId: string) => {
    setBusyId(jobId);
    try {
      await api.retryPrintJob(jobId);
      await refreshAll();
    } finally {
      setBusyId(null);
    }
  };

  return (
    <div className="page-shell">
      <header className="topbar">
        <div className="brand">
          <div className="brand-badge">TI</div>
          <div>
            <h1 className="brand-title">Painel TI — Fila & Impressão de Termos</h1>
            <p className="brand-subtitle row-wrap" style={{ gap: '0.45rem' }}>
              <span>
                {connected ? (
                  <span className="row-wrap" style={{ gap: 4, color: 'var(--success)' }}>
                    <Wifi size={13} /> Tempo real conectado
                  </span>
                ) : (
                  <span className="row-wrap" style={{ gap: 4, color: 'var(--warning)' }}>
                    <WifiOff size={13} /> Reconectando...
                  </span>
                )}
              </span>
              {settings && (
                <span>• Modo impressão: <strong>{settings.printMode}</strong></span>
              )}
            </p>
          </div>
        </div>

        <div className="row-wrap">
          <button
            type="button"
            className="btn btn-primary btn-sm"
            disabled={summary.waitingCount === 0 || busyId === 'call-next'}
            onClick={handleCallNext}
          >
            <BellRing size={16} />
            Chamar próximo ({summary.waitingCount})
          </button>
          <button type="button" className="btn btn-secondary btn-sm" onClick={() => setShowQr(true)}>
            <QrCode size={16} />
            QR Code
          </button>
          <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('/tv')}>
            <Monitor size={16} />
            Tela TV
          </button>
          <button type="button" className="btn btn-secondary btn-sm" onClick={() => setShowSettings(true)}>
            <Settings size={16} />
            Configurações
          </button>
          <button type="button" className="btn btn-secondary btn-sm" onClick={() => onNavigate('/')}>
            Formulário Celular
          </button>
        </div>
      </header>

      <main className="container-wide">
        <div className="stats-grid">
          <div className="stat-card">
            <div className="stat-label">Aguardando na fila</div>
            <div className="stat-value" style={{ color: 'var(--warning)' }}>{summary.waitingCount}</div>
          </div>
          <div className="stat-card">
            <div className="stat-label">Em atendimento</div>
            <div className="stat-value" style={{ color: 'var(--primary)' }}>{summary.inServiceCount}</div>
          </div>
          <div className="stat-card">
            <div className="stat-label">Concluídos</div>
            <div className="stat-value" style={{ color: 'var(--success)' }}>{summary.completedTodayCount}</div>
          </div>
          <div className="stat-card">
            <div className="stat-label">Na fila de impressão</div>
            <div className="stat-value">{summary.pendingPrintJobsCount}</div>
          </div>
        </div>

        <div className="card">
          <div className="row-wrap" style={{ justifyContent: 'space-between', marginBottom: '0.75rem' }}>
            <div className="tabs" style={{ borderBottom: 'none', marginBottom: 0, paddingBottom: 0 }}>
              <button
                type="button"
                className={`tab-btn ${activeTab === 'queue' ? 'active' : ''}`}
                onClick={() => setActiveTab('queue')}
              >
                Fila de Atendimento ({filteredTickets.length})
              </button>
              <button
                type="button"
                className={`tab-btn ${activeTab === 'print' ? 'active' : ''}`}
                onClick={() => setActiveTab('print')}
              >
                Fila de Impressão ({printJobs.length})
              </button>
            </div>

            <button type="button" className="btn btn-secondary btn-sm" onClick={refreshAll}>
              <RefreshCw size={15} />
              Atualizar
            </button>
          </div>

          {activeTab === 'queue' ? (
            <div className="stack-md">
              <div className="row-wrap" style={{ justifyContent: 'space-between' }}>
                <div className="row-wrap">
                  <button
                    type="button"
                    className={`btn btn-sm ${filterMode === 'active' ? 'btn-primary' : 'btn-secondary'}`}
                    onClick={() => setFilterMode('active')}
                  >
                    Ativos na fila
                  </button>
                  <button
                    type="button"
                    className={`btn btn-sm ${filterMode === 'all' && scope === 'today' ? 'btn-primary' : 'btn-secondary'}`}
                    onClick={() => {
                      setScope('today');
                      setFilterMode('all');
                    }}
                  >
                    Todos hoje
                  </button>
                  <button
                    type="button"
                    className={`btn btn-sm ${scope === 'all' && filterMode === 'all' ? 'btn-primary' : 'btn-secondary'}`}
                    onClick={() => {
                      setScope('all');
                      setFilterMode('all');
                    }}
                  >
                    Histórico geral
                  </button>
                </div>

                <input
                  type="search"
                  placeholder="Buscar por nome, senha, série ou patrimônio..."
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                  style={{
                    minHeight: 38,
                    padding: '0.4rem 0.75rem',
                    borderRadius: 10,
                    border: '1px solid var(--border)',
                    minWidth: 260,
                    flex: '0 1 340px'
                  }}
                />
              </div>

              <div className="table-wrap">
                <table className="data-table">
                  <thead>
                    <tr>
                      <th>Senha</th>
                      <th>Colaborador</th>
                      <th>Motivo</th>
                      <th>Equipamento</th>
                      <th>Termos / Impressão</th>
                      <th>Status</th>
                      <th>Ações</th>
                    </tr>
                  </thead>
                  <tbody>
                    {filteredTickets.length === 0 ? (
                      <tr>
                        <td colSpan={7} className="muted" style={{ textAlign: 'center', padding: '2rem' }}>
                          Nenhum atendimento encontrado neste filtro.
                        </td>
                      </tr>
                    ) : (
                      filteredTickets.map((ticket) => (
                        <tr key={ticket.id}>
                          <td>
                            <div className="ticket-pill">{ticket.ticketCode}</div>
                            <div className="small muted">{formatTime(ticket.createdAt)}</div>
                          </td>
                          <td>
                            <strong>{ticket.employeeName}</strong>
                            <div className="small muted">
                              {ticket.role} • {ticket.project || 'Sem projeto'}
                            </div>
                            {ticket.notes && (
                              <div className="small" style={{ color: 'var(--primary)', marginTop: 2 }}>
                                Obs.: {ticket.notes}
                              </div>
                            )}
                          </td>
                          <td>
                            <span className="badge badge-purple">{reasonLabel(ticket.reason)}</span>
                          </td>
                          <td>
                            {ticket.primaryEquipment.descricao || ticket.primaryEquipment.numeroSerie || ticket.primaryEquipment.patrimonio ? (
                              <div className="small">
                                <div><strong>{ticket.primaryEquipment.descricao || 'Notebook'}</strong></div>
                                <div className="muted">
                                  Série: {ticket.primaryEquipment.numeroSerie || '—'} • Pat.: {ticket.primaryEquipment.patrimonio || '—'}
                                </div>
                              </div>
                            ) : (
                              <span className="small muted">A preencher pelo TI</span>
                            )}
                          </td>
                          <td>
                            {ticket.generatedTerms.length === 0 ? (
                              <span className="small muted">Nenhum termo gerado</span>
                            ) : (
                              <div className="stack-sm" style={{ gap: '0.35rem' }}>
                                {ticket.generatedTerms.map((term) => (
                                  <div key={term.id} className="row-wrap" style={{ gap: '0.35rem' }}>
                                    <span className={printStatusBadgeClass(term.latestPrintStatus)}>
                                      {term.termType === 'Responsabilidade' ? 'Resp.' : 'Devol.'}: {printStatusLabel(term.latestPrintStatus)}
                                    </span>
                                    {term.pdfPath && (
                                      <a
                                        href={`/api/terms/${term.id}/pdf`}
                                        target="_blank"
                                        rel="noreferrer"
                                        className="small"
                                        title={`Abrir ${termTypeLabel(term.termType)}`}
                                      >
                                        PDF
                                      </a>
                                    )}
                                  </div>
                                ))}
                              </div>
                            )}
                          </td>
                          <td>
                            <span className={statusBadgeClass(ticket.status)}>{statusLabel(ticket.status)}</span>
                          </td>
                          <td>
                            <div className="row-wrap" style={{ gap: '0.35rem' }}>
                              {ticket.status === 'Aguardando' && (
                                <button
                                  type="button"
                                  className="btn btn-primary btn-sm"
                                  disabled={busyId === ticket.id}
                                  onClick={() => handleQuickStatus(ticket, 'EmAtendimento')}
                                >
                                  Chamar
                                </button>
                              )}
                              <button
                                type="button"
                                className="btn btn-secondary btn-sm"
                                onClick={() => setSelectedTicket(ticket)}
                              >
                                <Edit3 size={14} />
                                Atender / Termos
                              </button>
                              {ticket.status !== 'Concluido' && ticket.status !== 'Cancelado' && (
                                <button
                                  type="button"
                                  className="btn btn-success btn-sm"
                                  disabled={busyId === ticket.id}
                                  onClick={() => handleQuickStatus(ticket, 'Concluido')}
                                >
                                  <CheckCircle2 size={14} />
                                  Concluir
                                </button>
                              )}
                            </div>
                          </td>
                        </tr>
                      ))
                    )}
                  </tbody>
                </table>
              </div>
            </div>
          ) : (
            <div className="table-wrap">
              <table className="data-table">
                <thead>
                  <tr>
                    <th>Senha</th>
                    <th>Colaborador</th>
                    <th>Termo</th>
                    <th>Modo</th>
                    <th>Status</th>
                    <th>Ações</th>
                  </tr>
                </thead>
                <tbody>
                  {printJobs.length === 0 ? (
                    <tr>
                      <td colSpan={6} className="muted" style={{ textAlign: 'center', padding: '2rem' }}>
                        Nenhum trabalho de impressão registrado ainda.
                      </td>
                    </tr>
                  ) : (
                    printJobs.map((job) => (
                      <tr key={job.id}>
                        <td>
                          <span className="ticket-pill">{job.ticketCode}</span>
                          <div className="small muted">{formatTime(job.createdAt)}</div>
                        </td>
                        <td><strong>{job.employeeName}</strong></td>
                        <td>{termTypeLabel(job.termType)}</td>
                        <td className="small muted">{job.targetMode} (tent. {job.attempts})</td>
                        <td>
                          <span className={printStatusBadgeClass(job.status)}>{printStatusLabel(job.status)}</span>
                          {job.errorMessage && (
                            <div className="small" style={{ color: 'var(--danger)', marginTop: 3 }}>
                              {job.errorMessage}
                            </div>
                          )}
                        </td>
                        <td>
                          <div className="row-wrap">
                            <a
                              className="btn btn-secondary btn-sm"
                              href={`/api/terms/${job.termId}/pdf`}
                              target="_blank"
                              rel="noreferrer"
                            >
                              <FileText size={14} />
                              PDF
                            </a>
                            <button
                              type="button"
                              className="btn btn-primary btn-sm"
                              disabled={busyId === job.id}
                              onClick={() => handleRetryJob(job.id)}
                            >
                              <Printer size={14} />
                              Reimprimir
                            </button>
                          </div>
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </main>

      <TicketDetailModal
        ticket={selectedTicket}
        onClose={() => setSelectedTicket(null)}
        onUpdated={(updated) => {
          setSelectedTicket(updated);
          refreshAll();
        }}
      />

      <QrCodeDialog open={showQr} onClose={() => setShowQr(false)} />

      <SettingsDialog
        open={showSettings}
        settings={settings}
        onSaved={(saved) => {
          setSettings(saved);
          refreshAll();
        }}
        onClose={() => setShowSettings(false)}
      />
    </div>
  );
}
