export type VisitReason = 'Admissao' | 'Devolucao' | 'Manutencao';
export type QueueStatus = 'Aguardando' | 'EmAtendimento' | 'Concluido' | 'Cancelado';
export type TermType = 'Responsabilidade' | 'Devolucao';
export type PrintJobStatus = 'Pending' | 'Printing' | 'Printed' | 'Failed' | 'Skipped';

export interface EquipmentRow {
  numeroSerie: string;
  patrimonio: string;
}

export interface EquipmentData {
  itens: string;
  quantidade: string;
  descricao: string;
  configuracao: string;
  numeroSerie: string;
  patrimonio: string;
  extras: EquipmentRow[];
}

export interface GeneratedTerm {
  id: string;
  ticketId: string;
  termType: TermType;
  docxPath: string;
  pdfPath?: string | null;
  fileName: string;
  createdAt: string;
  latestPrintStatus: PrintJobStatus;
  latestPrintError?: string | null;
}

export interface QueueTicket {
  id: string;
  ticketNumber: number;
  ticketCode: string;
  ticketDate: string;
  createdAt: string;
  updatedAt: string;
  calledAt?: string | null;
  completedAt?: string | null;
  reason: VisitReason;
  status: QueueStatus;
  employeeName: string;
  role: string;
  project: string;
  notes?: string | null;
  primaryEquipment: EquipmentData;
  returnedEquipment?: EquipmentData | null;
  queuePosition: number;
  generatedTerms: GeneratedTerm[];
}

export interface QueueSummaryResponse {
  waitingCount: number;
  inServiceCount: number;
  completedTodayCount: number;
  pendingPrintJobsCount: number;
  tickets: QueueTicket[];
}

export interface PrintJob {
  id: string;
  termId: string;
  ticketId: string;
  ticketCode: string;
  employeeName: string;
  termType: TermType;
  pdfPath: string;
  docxPath: string;
  status: PrintJobStatus;
  targetMode: string;
  errorMessage?: string | null;
  attempts: number;
  createdAt: string;
  printedAt?: string | null;
}

export interface AppSettings {
  autoPrintOnSubmit: boolean;
  autoPrintOnTiGenerate: boolean;
  requireSerialOrAssetForAutoPrint: boolean;
  printMode: 'windows-agent' | 'cups' | 'manual';
  cupsPrinterName: string;
  defaultCity: string;
  defaultProject: string;
  defaultItems: string;
  defaultQuantity: string;
  publicBaseUrl: string;
}

export interface NetworkInfo {
  effectiveBaseUrl: string;
  suggestedUrls: string[];
  requestOrigin: string;
  hostAddressDetected: boolean;
  canGenerateQr: boolean;
}

export interface CreateQueueTicketPayload {
  reason: VisitReason;
  employeeName: string;
  role: string;
  project: string;
  notes?: string;
  equipment?: EquipmentData;
}

export interface UpdateQueueTicketPayload {
  reason?: VisitReason;
  employeeName?: string;
  role?: string;
  project?: string;
  notes?: string;
  primaryEquipment?: EquipmentData;
  returnedEquipment?: EquipmentData | null;
}

export interface GenerateTermsPayload {
  termTypes: TermType[];
  printImmediately?: boolean;
  updates?: UpdateQueueTicketPayload;
}
