import { useCallback, useEffect, useState } from 'react';
import {
  AlertCircle,
  CheckCircle2,
  ChevronDown,
  ChevronUp,
  Clock,
  Laptop,
  RotateCcw,
  Send,
  Undo2,
  Wrench
} from 'lucide-react';
import { api, createQueueHubConnection } from '../api';
import { EquipmentFields } from '../components/EquipmentFields';
import type { EquipmentData, QueueTicket, VisitReason } from '../types';
import {
  emptyEquipment,
  formatTime,
  printStatusLabel,
  reasonLabel,
  statusBadgeClass,
  statusLabel,
  termTypeLabel
} from '../utils/labels';

const ACTIVE_TICKET_KEY = 'autotermo_active_ticket_id';

export function EmployeePortal({ onNavigate }: { onNavigate: (path: string) => void }) {
  const [reason, setReason] = useState<VisitReason>('Admissao');
  const [employeeName, setEmployeeName] = useState('');
  const [role, setRole] = useState('');
  const [project, setProject] = useState('MACAE 38');
  const [notes, setNotes] = useState('');
  const [equipment, setEquipment] = useState<EquipmentData>(() => emptyEquipment());
  const [showEquipmentDetails, setShowEquipmentDetails] = useState(false);

  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [activeTicket, setActiveTicket] = useState<QueueTicket | null>(null);

  const loadTicket = useCallback(async (ticketId: string) => {
    try {
      const ticket = await api.getTicket(ticketId);
      setActiveTicket(ticket);
    } catch {
      localStorage.removeItem(ACTIVE_TICKET_KEY);
      setActiveTicket(null);
    }
  }, []);

  useEffect(() => {
    api.getSettings()
      .then((s) => {
        if (s.defaultProject) setProject(s.defaultProject);
        setEquipment((prev) => ({
          ...prev,
          itens: s.defaultItems || prev.itens,
          quantidade: s.defaultQuantity || prev.quantidade
        }));
      })
      .catch(() => {});

    const savedId = localStorage.getItem(ACTIVE_TICKET_KEY);
    if (savedId) {
      loadTicket(savedId);
    }
  }, [loadTicket]);

  // Real-time updates while viewing ticket status
  useEffect(() => {
    if (!activeTicket?.id) return;

    const conn = createQueueHubConnection();
    const ticketId = activeTicket.id;

    conn.on('TicketUpdated', (updatedId: string) => {
      if (updatedId === ticketId) {
        loadTicket(ticketId);
      }
    });
    conn.on('QueueUpdated', () => {
      loadTicket(ticketId);
    });

    conn.start()
      .then(() => conn.invoke('JoinTicketGroup', ticketId))
      .catch(() => {});

    const poll = window.setInterval(() => loadTicket(ticketId), 12000);

    return () => {
      window.clearInterval(poll);
      conn.stop().catch(() => {});
    };
  }, [activeTicket?.id, loadTicket]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);

    if (!employeeName.trim() || !role.trim()) {
      setError('Preencha seu nome completo e cargo para entrar na fila.');
      return;
    }

    setSubmitting(true);
    try {
      const created = await api.createTicket({
        reason,
        employeeName: employeeName.trim(),
        role: role.trim(),
        project: project.trim(),
        notes: notes.trim() || undefined,
        equipment
      });
      localStorage.setItem(ACTIVE_TICKET_KEY, created.id);
      setActiveTicket(created);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Erro ao enviar atendimento.');
    } finally {
      setSubmitting(false);
    }
  };

  const resetForNewTicket = () => {
    localStorage.removeItem(ACTIVE_TICKET_KEY);
    setActiveTicket(null);
    setEmployeeName('');
    setRole('');
    setNotes('');
    setEquipment((prev) => ({
      ...emptyEquipment({ items: prev.itens, quantity: prev.quantidade })
    }));
    setError(null);
  };

  return (
    <div className="page-shell">
      <header className="topbar">
        <div className="brand">
          <div className="brand-badge">TI</div>
          <div>
            <h1 className="brand-title">Infotec — Atendimento TI</h1>
            <p className="brand-subtitle">Preenchimento de termos e fila de atendimento</p>
          </div>
        </div>
        <button
          type="button"
          className="btn btn-secondary btn-sm"
          onClick={() => onNavigate('/ti')}
        >
          Painel TI
        </button>
      </header>

      <main className="container-mobile">
        {activeTicket ? (
          <section className="stack-md" aria-live="polite">
            <div className="ticket-hero">
              <div className="small" style={{ opacity: 0.9 }}>Sua senha na fila</div>
              <div className="ticket-code-big">{activeTicket.ticketCode}</div>
              <div style={{ fontWeight: 600 }}>{activeTicket.employeeName}</div>
              <div className="small" style={{ opacity: 0.9, marginTop: '0.35rem' }}>
                {reasonLabel(activeTicket.reason)} • Enviado às {formatTime(activeTicket.createdAt)}
              </div>
            </div>

            <div className="card stack-sm">
              <div className="row-wrap" style={{ justifyContent: 'space-between' }}>
                <strong>Status atual</strong>
                <span className={statusBadgeClass(activeTicket.status)}>
                  {statusLabel(activeTicket.status)}
                </span>
              </div>

              {activeTicket.status === 'Aguardando' && (
                <div className="alert alert-info">
                  <Clock size={18} style={{ flexShrink: 0, marginTop: 2 }} />
                  <div>
                    {activeTicket.queuePosition <= 1 ? (
                      <strong>Você é o próximo!</strong>
                    ) : (
                      <>
                        Posição na fila: <strong>{activeTicket.queuePosition}º</strong> ({activeTicket.queuePosition - 1} na sua frente).
                      </>
                    )}
                    <div className="small">Aguarde ser chamado pelo setor de TI.</div>
                  </div>
                </div>
              )}

              {activeTicket.status === 'EmAtendimento' && (
                <div className="alert alert-success">
                  <CheckCircle2 size={18} style={{ flexShrink: 0, marginTop: 2 }} />
                  <div>
                    <strong>É a sua vez!</strong>
                    <div className="small">Dirija-se ao atendimento de TI para retirar/entregar seu equipamento e assinar o termo.</div>
                  </div>
                </div>
              )}

              {activeTicket.status === 'Concluido' && (
                <div className="alert alert-success">
                  <CheckCircle2 size={18} style={{ flexShrink: 0, marginTop: 2 }} />
                  <div>
                    <strong>Atendimento concluído.</strong>
                    <div className="small">Obrigado! Você já pode iniciar um novo atendimento se precisar.</div>
                  </div>
                </div>
              )}

              {activeTicket.generatedTerms.length > 0 ? (
                <div className="stack-sm" style={{ marginTop: '0.25rem' }}>
                  <strong className="small">Termos gerados:</strong>
                  {activeTicket.generatedTerms.map((term) => (
                    <div
                      key={term.id}
                      className="row-wrap"
                      style={{
                        justifyContent: 'space-between',
                        padding: '0.55rem 0.7rem',
                        background: 'var(--surface-muted)',
                        borderRadius: 10
                      }}
                    >
                      <span className="small" style={{ fontWeight: 600 }}>
                        {termTypeLabel(term.termType)}
                      </span>
                      <span className="small muted">{printStatusLabel(term.latestPrintStatus)}</span>
                    </div>
                  ))}
                </div>
              ) : (
                <p className="small muted" style={{ margin: 0 }}>
                  {activeTicket.reason === 'Manutencao'
                    ? 'Atendimento de manutenção registrado. O TI verificará na hora se haverá necessidade de termo ou troca.'
                    : 'Aguardando geração do termo pelo TI.'}
                </p>
              )}
            </div>

            <button type="button" className="btn btn-secondary" onClick={resetForNewTicket}>
              <RotateCcw size={16} />
              Fazer novo cadastro
            </button>
          </section>
        ) : (
          <form className="stack-md" onSubmit={handleSubmit}>
            <section className="card stack-sm">
              <h2 style={{ margin: 0, fontSize: '1.05rem' }}>1. Qual o motivo da sua vinda?</h2>
              <div className="reason-grid" role="radiogroup" aria-label="Motivo da vinda">
                <button
                  type="button"
                  role="radio"
                  aria-checked={reason === 'Admissao'}
                  className={`reason-option ${reason === 'Admissao' ? 'selected' : ''}`}
                  onClick={() => setReason('Admissao')}
                >
                  <span className="reason-icon"><Laptop size={20} /></span>
                  <span>
                    <span className="reason-title">Admissão de Notebook</span>
                    <span className="reason-desc">Estou retirando um notebook. Prepara o Termo de Responsabilidade.</span>
                  </span>
                </button>

                <button
                  type="button"
                  role="radio"
                  aria-checked={reason === 'Devolucao'}
                  className={`reason-option ${reason === 'Devolucao' ? 'selected' : ''}`}
                  onClick={() => {
                    setReason('Devolucao');
                    setShowEquipmentDetails(true);
                  }}
                >
                  <span className="reason-icon"><Undo2 size={20} /></span>
                  <span>
                    <span className="reason-title">Devolução de Notebook</span>
                    <span className="reason-desc">Estou devolvendo um notebook. Prepara o Termo de Devolução.</span>
                  </span>
                </button>

                <button
                  type="button"
                  role="radio"
                  aria-checked={reason === 'Manutencao'}
                  className={`reason-option ${reason === 'Manutencao' ? 'selected' : ''}`}
                  onClick={() => setReason('Manutencao')}
                >
                  <span className="reason-icon"><Wrench size={20} /></span>
                  <span>
                    <span className="reason-title">Manutenção / Suporte</span>
                    <span className="reason-desc">Entra na fila do TI. Se precisar de troca, o TI gera os termos na hora.</span>
                  </span>
                </button>
              </div>
            </section>

            <section className="card stack-sm">
              <h2 style={{ margin: 0, fontSize: '1.05rem' }}>2. Seus dados</h2>

              <div className="field">
                <label htmlFor="emp-name">Nome completo *</label>
                <input
                  id="emp-name"
                  name="name"
                  type="text"
                  autoComplete="name"
                  required
                  placeholder="Digite seu nome completo"
                  value={employeeName}
                  onChange={(e) => setEmployeeName(e.target.value)}
                />
              </div>

              <div className="grid-2">
                <div className="field">
                  <label htmlFor="emp-role">Cargo *</label>
                  <input
                    id="emp-role"
                    name="organization-title"
                    type="text"
                    autoComplete="organization-title"
                    required
                    placeholder="Ex.: Engenheiro de Planejamento"
                    value={role}
                    onChange={(e) => setRole(e.target.value)}
                  />
                </div>
                <div className="field">
                  <label htmlFor="emp-project">Projeto</label>
                  <input
                    id="emp-project"
                    type="text"
                    placeholder="Ex.: MACAE 38"
                    value={project}
                    onChange={(e) => setProject(e.target.value)}
                  />
                </div>
              </div>

              {reason === 'Manutencao' && (
                <div className="field">
                  <label htmlFor="emp-notes">Qual o problema ou solicitação? (opcional)</label>
                  <textarea
                    id="emp-notes"
                    placeholder="Ex.: Notebook não carrega / tela piscando / troca de máquina"
                    value={notes}
                    onChange={(e) => setNotes(e.target.value)}
                  />
                </div>
              )}
            </section>

            <section className="card stack-sm">
              <button
                type="button"
                className="row-wrap"
                style={{
                  justifyContent: 'space-between',
                  width: '100%',
                  background: 'none',
                  border: 'none',
                  padding: 0,
                  cursor: 'pointer',
                  textAlign: 'left',
                  color: 'inherit'
                }}
                onClick={() => setShowEquipmentDetails((v) => !v)}
                aria-expanded={showEquipmentDetails}
              >
                <div>
                  <h2 style={{ margin: 0, fontSize: '1.02rem' }}>3. Dados do equipamento (opcional)</h2>
                  <p className="small muted" style={{ margin: '0.15rem 0 0' }}>
                    Preencha se souber o patrimônio/série; caso contrário o TI completa na hora.
                  </p>
                </div>
                {showEquipmentDetails ? <ChevronUp size={20} /> : <ChevronDown size={20} />}
              </button>

              {showEquipmentDetails && (
                <div style={{ marginTop: '0.5rem' }}>
                  <EquipmentFields
                    idPrefix="emp-eq"
                    value={equipment}
                    onChange={setEquipment}
                    compact
                  />
                </div>
              )}
            </section>

            {error && (
              <div className="alert alert-error" role="alert">
                <AlertCircle size={18} style={{ flexShrink: 0, marginTop: 2 }} />
                <span>{error}</span>
              </div>
            )}

            <button
              type="submit"
              className="btn btn-primary"
              disabled={submitting}
              style={{ width: '100%', minHeight: 50, fontSize: '1rem' }}
            >
              <Send size={18} />
              {submitting ? 'Enviando e entrando na fila...' : 'Entrar na fila do TI'}
            </button>
          </form>
        )}
      </main>
    </div>
  );
}
