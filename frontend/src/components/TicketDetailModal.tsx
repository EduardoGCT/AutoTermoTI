import { useEffect, useRef, useState } from 'react';
import {
  AlertCircle,
  CheckCircle2,
  Download,
  FileText,
  Printer,
  Save,
  X
} from 'lucide-react';
import { api } from '../api';
import type { EquipmentData, QueueTicket, TermType, VisitReason } from '../types';
import {
  emptyEquipment,
  formatTime,
  printStatusBadgeClass,
  printStatusLabel,
  reasonLabel,
  statusBadgeClass,
  statusLabel,
  termTypeLabel
} from '../utils/labels';
import { EquipmentFields } from './EquipmentFields';

interface TicketDetailModalProps {
  ticket: QueueTicket | null;
  onClose: () => void;
  onUpdated: (ticket: QueueTicket) => void;
}

export function TicketDetailModal({ ticket, onClose, onUpdated }: TicketDetailModalProps) {
  const dialogRef = useRef<HTMLDialogElement>(null);

  const [reason, setReason] = useState<VisitReason>('Admissao');
  const [employeeName, setEmployeeName] = useState('');
  const [role, setRole] = useState('');
  const [project, setProject] = useState('');
  const [notes, setNotes] = useState('');
  const [primaryEquipment, setPrimaryEquipment] = useState<EquipmentData>(() => emptyEquipment());
  const [useSeparateReturned, setUseSeparateReturned] = useState(false);
  const [returnedEquipment, setReturnedEquipment] = useState<EquipmentData>(() => emptyEquipment());
  const [printOnGenerate, setPrintOnGenerate] = useState(true);
  const [busy, setBusy] = useState(false);
  const [feedback, setFeedback] = useState<{ type: 'error' | 'success'; text: string } | null>(null);

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) return;

    if (ticket) {
      setReason(ticket.reason);
      setEmployeeName(ticket.employeeName);
      setRole(ticket.role);
      setProject(ticket.project);
      setNotes(ticket.notes ?? '');
      setPrimaryEquipment(ticket.primaryEquipment ?? emptyEquipment());
      setUseSeparateReturned(Boolean(ticket.returnedEquipment));
      setReturnedEquipment(ticket.returnedEquipment ?? ticket.primaryEquipment ?? emptyEquipment());
      setFeedback(null);

      if (!dialog.open) {
        dialog.showModal();
      }
    } else if (dialog.open) {
      dialog.close();
    }
  }, [ticket]);

  if (!ticket) {
    return <dialog ref={dialogRef} className="app-dialog" />;
  }

  const buildUpdatePayload = () => ({
    reason,
    employeeName: employeeName.trim(),
    role: role.trim(),
    project: project.trim(),
    notes: notes.trim(),
    primaryEquipment,
    returnedEquipment: useSeparateReturned ? returnedEquipment : null
  });

  const handleSave = async () => {
    setBusy(true);
    setFeedback(null);
    try {
      const updated = await api.updateTicket(ticket.id, buildUpdatePayload());
      onUpdated(updated);
      setFeedback({ type: 'success', text: 'Dados salvos com sucesso.' });
    } catch (err) {
      setFeedback({ type: 'error', text: err instanceof Error ? err.message : 'Erro ao salvar.' });
    } finally {
      setBusy(false);
    }
  };

  const handleGenerateTerms = async (termTypes: TermType[]) => {
    setBusy(true);
    setFeedback(null);
    try {
      const updated = await api.generateTerms(ticket.id, {
        termTypes,
        printImmediately: printOnGenerate,
        updates: buildUpdatePayload()
      });
      onUpdated(updated);
      setFeedback({
        type: 'success',
        text: printOnGenerate
          ? 'Termo(s) gerado(s) e enviado(s) para a fila de impressão!'
          : 'Termo(s) gerado(s) com sucesso!'
      });
    } catch (err) {
      setFeedback({ type: 'error', text: err instanceof Error ? err.message : 'Erro ao gerar termos.' });
    } finally {
      setBusy(false);
    }
  };

  const handleComplete = async () => {
    setBusy(true);
    setFeedback(null);
    try {
      await api.updateTicket(ticket.id, buildUpdatePayload());
      const updated = await api.updateStatus(ticket.id, 'Concluido');
      onUpdated(updated);
      onClose();
    } catch (err) {
      setFeedback({ type: 'error', text: err instanceof Error ? err.message : 'Erro ao concluir.' });
    } finally {
      setBusy(false);
    }
  };

  const handleReprint = async (termId: string) => {
    setBusy(true);
    setFeedback(null);
    try {
      await api.reprintTerm(termId);
      const refreshed = await api.getTicket(ticket.id);
      onUpdated(refreshed);
      setFeedback({ type: 'success', text: 'Termo reenviado para a fila de impressão.' });
    } catch (err) {
      setFeedback({ type: 'error', text: err instanceof Error ? err.message : 'Erro ao reimprimir.' });
    } finally {
      setBusy(false);
    }
  };

  return (
    <dialog
      ref={dialogRef}
      className="app-dialog"
      onClose={onClose}
      onCancel={(e) => {
        e.preventDefault();
        onClose();
      }}
    >
      <div className="dialog-header">
        <div>
          <div className="row-wrap">
            <span className="ticket-pill">{ticket.ticketCode}</span>
            <strong style={{ fontSize: '1.05rem' }}>{ticket.employeeName}</strong>
            <span className={statusBadgeClass(ticket.status)}>{statusLabel(ticket.status)}</span>
          </div>
          <div className="small muted">
            {reasonLabel(ticket.reason)} • Chegou às {formatTime(ticket.createdAt)}
          </div>
        </div>
        <button type="button" className="btn btn-secondary btn-sm" onClick={onClose} aria-label="Fechar modal">
          <X size={18} />
        </button>
      </div>

      <div className="dialog-body stack-md">
        {feedback && (
          <div className={`alert ${feedback.type === 'error' ? 'alert-error' : 'alert-success'}`} role="alert">
            {feedback.type === 'error' ? <AlertCircle size={18} /> : <CheckCircle2 size={18} />}
            <span>{feedback.text}</span>
          </div>
        )}

        <section className="stack-sm">
          <h3 style={{ margin: 0, fontSize: '0.96rem' }}>Dados do Colaborador</h3>
          <div className="grid-2">
            <div className="field">
              <label htmlFor="ti-name">Nome completo</label>
              <input
                id="ti-name"
                type="text"
                value={employeeName}
                onChange={(e) => setEmployeeName(e.target.value)}
              />
            </div>
            <div className="field">
              <label htmlFor="ti-reason">Motivo</label>
              <select
                id="ti-reason"
                value={reason}
                onChange={(e) => setReason(e.target.value as VisitReason)}
              >
                <option value="Admissao">Admissão de Notebook</option>
                <option value="Devolucao">Devolução de Notebook</option>
                <option value="Manutencao">Manutenção / Suporte</option>
              </select>
            </div>
          </div>

          <div className="grid-2">
            <div className="field">
              <label htmlFor="ti-role">Cargo</label>
              <input
                id="ti-role"
                type="text"
                value={role}
                onChange={(e) => setRole(e.target.value)}
              />
            </div>
            <div className="field">
              <label htmlFor="ti-project">Projeto</label>
              <input
                id="ti-project"
                type="text"
                value={project}
                onChange={(e) => setProject(e.target.value)}
              />
            </div>
          </div>

          <div className="field">
            <label htmlFor="ti-notes">Observações / Atendimento</label>
            <textarea
              id="ti-notes"
              placeholder="Anotações sobre manutenção, troca ou observações..."
              value={notes}
              onChange={(e) => setNotes(e.target.value)}
            />
          </div>
        </section>

        <section className="collapsible-box stack-sm">
          <div className="row-wrap" style={{ justifyContent: 'space-between' }}>
            <h3 style={{ margin: 0, fontSize: '0.96rem' }}>
              {useSeparateReturned ? 'Equipamento Novo / Entregue (Termo de Responsabilidade)' : 'Dados do Equipamento'}
            </h3>
          </div>
          <EquipmentFields
            idPrefix="ti-primary"
            value={primaryEquipment}
            onChange={setPrimaryEquipment}
            allowExtras
          />

          <label className="checkbox-row small" style={{ marginTop: '0.25rem' }}>
            <input
              type="checkbox"
              checked={useSeparateReturned}
              onChange={(e) => setUseSeparateReturned(e.target.checked)}
            />
            <span>Troca de notebook: usar dados diferentes para o equipamento devolvido (Termo de Devolução)</span>
          </label>

          {useSeparateReturned && (
            <div className="stack-sm" style={{ paddingTop: '0.5rem', borderTop: '1px solid var(--border)' }}>
              <h4 style={{ margin: 0, fontSize: '0.92rem' }}>Equipamento Devolvido (Termo de Devolução)</h4>
              <EquipmentFields
                idPrefix="ti-returned"
                value={returnedEquipment}
                onChange={setReturnedEquipment}
                allowExtras
              />
            </div>
          )}
        </section>

        <section className="stack-sm">
          <div className="row-wrap" style={{ justifyContent: 'space-between' }}>
            <h3 style={{ margin: 0, fontSize: '0.96rem' }}>Gerar Termos & Imprimir</h3>
            <label className="checkbox-row small">
              <input
                type="checkbox"
                checked={printOnGenerate}
                onChange={(e) => setPrintOnGenerate(e.target.checked)}
              />
              <span>Enviar automaticamente para impressora</span>
            </label>
          </div>

          <div className="row-wrap">
            <button type="button" className="btn btn-secondary" disabled={busy} onClick={handleSave}>
              <Save size={16} />
              Salvar dados
            </button>
            <button
              type="button"
              className="btn btn-primary"
              disabled={busy}
              onClick={() => handleGenerateTerms(['Responsabilidade'])}
            >
              <Printer size={16} />
              Gerar Responsabilidade
            </button>
            <button
              type="button"
              className="btn btn-primary"
              disabled={busy}
              onClick={() => handleGenerateTerms(['Devolucao'])}
            >
              <Printer size={16} />
              Gerar Devolução
            </button>
            <button
              type="button"
              className="btn btn-secondary"
              disabled={busy}
              onClick={() => handleGenerateTerms(['Devolucao', 'Responsabilidade'])}
            >
              <Printer size={16} />
              Gerar Ambos (Troca)
            </button>
            <button
              type="button"
              className="btn btn-success"
              disabled={busy}
              onClick={handleComplete}
            >
              <CheckCircle2 size={16} />
              {ticket.generatedTerms.length === 0 ? 'Concluir sem Termo' : 'Concluir Atendimento'}
            </button>
          </div>
        </section>

        {ticket.generatedTerms.length > 0 && (
          <section className="stack-sm">
            <h3 style={{ margin: 0, fontSize: '0.96rem' }}>Termos já gerados ({ticket.generatedTerms.length})</h3>
            {ticket.generatedTerms.map((term) => (
              <div
                key={term.id}
                className="row-wrap"
                style={{
                  justifyContent: 'space-between',
                  padding: '0.65rem 0.85rem',
                  border: '1px solid var(--border-subtle)',
                  borderRadius: 10
                }}
              >
                <div>
                  <div style={{ fontWeight: 700, fontSize: '0.9rem' }}>{termTypeLabel(term.termType)}</div>
                  <div className="small muted">{term.fileName}</div>
                  <div style={{ marginTop: '0.25rem' }}>
                    <span className={printStatusBadgeClass(term.latestPrintStatus)}>
                      {printStatusLabel(term.latestPrintStatus)}
                    </span>
                    {term.latestPrintError && (
                      <span className="small" style={{ color: 'var(--danger)', marginLeft: '0.5rem' }}>
                        {term.latestPrintError}
                      </span>
                    )}
                  </div>
                </div>
                <div className="row-wrap">
                  {term.pdfPath && (
                    <a
                      className="btn btn-secondary btn-sm"
                      href={`/api/terms/${term.id}/pdf`}
                      target="_blank"
                      rel="noreferrer"
                    >
                      <FileText size={15} />
                      Abrir PDF
                    </a>
                  )}
                  <a
                    className="btn btn-secondary btn-sm"
                    href={`/api/terms/${term.id}/docx`}
                    download
                  >
                    <Download size={15} />
                    DOCX
                  </a>
                  <button
                    type="button"
                    className="btn btn-primary btn-sm"
                    disabled={busy}
                    onClick={() => handleReprint(term.id)}
                  >
                    <Printer size={15} />
                    Reimprimir
                  </button>
                </div>
              </div>
            ))}
          </section>
        )}
      </div>
    </dialog>
  );
}
