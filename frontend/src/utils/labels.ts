import type { EquipmentData, PrintJobStatus, QueueStatus, TermType, VisitReason } from '../types';

export function reasonLabel(reason: VisitReason): string {
  switch (reason) {
    case 'Admissao':
      return 'Admissão de Notebook';
    case 'Devolucao':
      return 'Devolução de Notebook';
    case 'Manutencao':
      return 'Manutenção / Suporte';
  }
}

export function statusLabel(status: QueueStatus): string {
  switch (status) {
    case 'Aguardando':
      return 'Aguardando';
    case 'EmAtendimento':
      return 'Em atendimento';
    case 'Concluido':
      return 'Concluído';
    case 'Cancelado':
      return 'Cancelado';
  }
}

export function statusBadgeClass(status: QueueStatus): string {
  switch (status) {
    case 'Aguardando':
      return 'badge badge-waiting';
    case 'EmAtendimento':
      return 'badge badge-active';
    case 'Concluido':
      return 'badge badge-done';
    case 'Cancelado':
      return 'badge badge-cancel';
  }
}

export function termTypeLabel(termType: TermType): string {
  return termType === 'Responsabilidade'
    ? 'Termo de Responsabilidade'
    : 'Termo de Devolução';
}

export function printStatusLabel(status: PrintJobStatus): string {
  switch (status) {
    case 'Pending':
      return 'Na fila de impressão';
    case 'Printing':
      return 'Imprimindo...';
    case 'Printed':
      return 'Impresso';
    case 'Failed':
      return 'Falha na impressão';
    case 'Skipped':
      return 'Manual (sem auto-impressão)';
  }
}

export function printStatusBadgeClass(status: PrintJobStatus): string {
  switch (status) {
    case 'Pending':
    case 'Printing':
      return 'badge badge-active';
    case 'Printed':
      return 'badge badge-done';
    case 'Failed':
      return 'badge badge-danger';
    case 'Skipped':
      return 'badge badge-cancel';
  }
}

export function formatTime(iso: string): string {
  try {
    return new Intl.DateTimeFormat('pt-BR', {
      hour: '2-digit',
      minute: '2-digit'
    }).format(new Date(iso));
  } catch {
    return '';
  }
}

export function emptyEquipment(defaults?: { items?: string; quantity?: string }): EquipmentData {
  return {
    itens: defaults?.items ?? 'NOTEBOOK, CARREGADOR',
    quantidade: defaults?.quantity ?? '2',
    descricao: '',
    configuracao: '',
    numeroSerie: '',
    patrimonio: '',
    extras: []
  };
}
