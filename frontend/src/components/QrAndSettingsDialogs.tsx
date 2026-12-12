import { useEffect, useRef, useState } from 'react';
import { QRCodeSVG } from 'qrcode.react';
import { CheckCircle2, Printer, Save, X } from 'lucide-react';
import { api } from '../api';
import type { AppSettings, NetworkInfo } from '../types';

export function QrCodeDialog({
  open,
  onClose
}: {
  open: boolean;
  onClose: () => void;
}) {
  const dialogRef = useRef<HTMLDialogElement>(null);
  const [networkInfo, setNetworkInfo] = useState<NetworkInfo | null>(null);
  const [networkInfoError, setNetworkInfoError] = useState<string | null>(null);

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) return;
    if (open && !dialog.open) dialog.showModal();
    if (!open && dialog.open) dialog.close();
  }, [open]);

  useEffect(() => {
    if (!open) {
      setNetworkInfo(null);
      setNetworkInfoError(null);
      return;
    }

    let active = true;
    let loading = false;
    const refreshNetworkInfo = async () => {
      if (loading) return;
      loading = true;
      try {
        const info = await api.getNetworkInfo();
        if (active) {
          setNetworkInfo(info);
          setNetworkInfoError(null);
        }
      } catch (error) {
        if (active) {
          setNetworkInfo(null);
          setNetworkInfoError(error instanceof Error ? error.message : 'Não foi possível detectar o IP da rede.');
        }
      } finally {
        loading = false;
      }
    };

    setNetworkInfo(null);
    void refreshNetworkInfo();
    const intervalId = window.setInterval(refreshNetworkInfo, 15000);
    return () => {
      active = false;
      window.clearInterval(intervalId);
    };
  }, [open]);

  const targetUrl = networkInfo?.effectiveBaseUrl ?? '';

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
      <div className="dialog-header no-print">
        <strong>QR Code de Acesso para Colaboradores</strong>
        <button type="button" className="btn btn-secondary btn-sm" onClick={onClose} aria-label="Fechar">
          <X size={18} />
        </button>
      </div>
      <div className="dialog-body stack-md" style={{ textAlign: 'center', alignItems: 'center' }}>
        <div>
          <h2 style={{ margin: 0 }}>Infotec — Atendimento de TI</h2>
          <p className="muted" style={{ margin: '0.25rem 0 0' }}>
            Aponte a câmera do celular para preencher seu termo e entrar na fila
          </p>
        </div>

        {networkInfo?.canGenerateQr ? (
          <>
            <div style={{ padding: '1.25rem', background: '#fff', borderRadius: 16, border: '1px solid var(--border-subtle)' }}>
              <QRCodeSVG value={targetUrl} size={230} level="M" includeMargin />
            </div>

            <div className="stack-sm">
              <code style={{ fontSize: '0.95rem', fontWeight: 700, wordBreak: 'break-all' }}>{targetUrl}</code>
              {!networkInfo.hostAddressDetected && (
                <p className="small muted" style={{ margin: 0 }}>
                  IP automático do Windows ainda não detectado. Inicie o atualizador de QR Code no Windows.
                </p>
              )}
              {networkInfo.suggestedUrls.length > 1 && (
                <p className="small muted" style={{ margin: 0 }}>
                  Outros IPs detectados: {networkInfo.suggestedUrls.slice(1).join(' • ')}
                </p>
              )}
            </div>
          </>
        ) : networkInfo ? (
          <p className="muted" role="status">
            Nenhum IP da rede foi detectado. Inicie o atualizador de QR Code no Windows e aguarde a detecção.
          </p>
        ) : (
          <p className="muted" role="status">
            {networkInfoError ?? 'Detectando o endereço atual da rede...'}
          </p>
        )}

        <div className="row-wrap no-print">
          <button type="button" className="btn btn-primary" disabled={!networkInfo?.canGenerateQr} onClick={() => window.print()}>
            <Printer size={16} />
            Imprimir Cartaz QR Code
          </button>
          <a className="btn btn-secondary" href="/" target="_blank" rel="noreferrer">
            Abrir página do colaborador
          </a>
        </div>
      </div>
    </dialog>
  );
}

export function SettingsDialog({
  open,
  settings,
  onSaved,
  onClose
}: {
  open: boolean;
  settings: AppSettings | null;
  onSaved: (saved: AppSettings) => void;
  onClose: () => void;
}) {
  const dialogRef = useRef<HTMLDialogElement>(null);
  const [form, setForm] = useState<AppSettings | null>(null);
  const [saving, setSaving] = useState(false);
  const [savedMsg, setSavedMsg] = useState(false);

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) return;
    if (open && settings) {
      setForm({ ...settings });
      setSavedMsg(false);
      if (!dialog.open) dialog.showModal();
    } else if (!open && dialog.open) {
      dialog.close();
    }
  }, [open, settings]);

  if (!form) {
    return <dialog ref={dialogRef} className="app-dialog" />;
  }

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setSavedMsg(false);
    try {
      const saved = await api.updateSettings(form);
      onSaved(saved);
      setSavedMsg(true);
    } finally {
      setSaving(false);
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
        <strong>Configurações de Impressão e Padrões</strong>
        <button type="button" className="btn btn-secondary btn-sm" onClick={onClose} aria-label="Fechar">
          <X size={18} />
        </button>
      </div>

      <form className="dialog-body stack-md" onSubmit={handleSave}>
        {savedMsg && (
          <div className="alert alert-success">
            <CheckCircle2 size={18} />
            <span>Configurações salvas!</span>
          </div>
        )}

        <div className="field">
          <label htmlFor="cfg-print-mode">Modo de Impressão Automática</label>
          <select
            id="cfg-print-mode"
            value={form.printMode}
            onChange={(e) => setForm({ ...form, printMode: e.target.value as AppSettings['printMode'] })}
          >
            <option value="windows-agent">Agente Windows (notebook com Docker Desktop + impressora do Windows)</option>
            <option value="cups">CUPS dentro do Docker (impressora de rede IP/IPP ou servidor Linux)</option>
            <option value="manual">Somente manual (abrir PDF no navegador para imprimir)</option>
          </select>
        </div>

        {form.printMode === 'cups' && (
          <div className="field">
            <label htmlFor="cfg-cups-printer">Nome da impressora no CUPS (deixe vazio para padrão)</label>
            <input
              id="cfg-cups-printer"
              type="text"
              placeholder="Ex.: HP_LaserJet_TI"
              value={form.cupsPrinterName}
              onChange={(e) => setForm({ ...form, cupsPrinterName: e.target.value })}
            />
          </div>
        )}

        <div className="collapsible-box stack-sm">
          <label className="checkbox-row">
            <input
              type="checkbox"
              checked={form.autoPrintOnSubmit}
              onChange={(e) => setForm({ ...form, autoPrintOnSubmit: e.target.checked })}
            />
            <span>Imprimir automaticamente assim que o colaborador entrar na fila (Admissão / Devolução)</span>
          </label>

          <label className="checkbox-row">
            <input
              type="checkbox"
              checked={form.requireSerialOrAssetForAutoPrint}
              onChange={(e) => setForm({ ...form, requireSerialOrAssetForAutoPrint: e.target.checked })}
            />
            <span>Aguardar Série ou Patrimônio preenchido antes de disparar auto-impressão na entrada</span>
          </label>

          <label className="checkbox-row">
            <input
              type="checkbox"
              checked={form.autoPrintOnTiGenerate}
              onChange={(e) => setForm({ ...form, autoPrintOnTiGenerate: e.target.checked })}
            />
            <span>Imprimir automaticamente quando o TI gerar/atualizar um termo na fila</span>
          </label>
        </div>

        <div className="grid-2">
          <div className="field">
            <label htmlFor="cfg-project">Projeto padrão</label>
            <input
              id="cfg-project"
              type="text"
              value={form.defaultProject}
              onChange={(e) => setForm({ ...form, defaultProject: e.target.value })}
            />
          </div>
          <div className="field">
            <label htmlFor="cfg-items">Itens padrão</label>
            <input
              id="cfg-items"
              type="text"
              value={form.defaultItems}
              onChange={(e) => setForm({ ...form, defaultItems: e.target.value })}
            />
          </div>
        </div>

        <div className="field">
          <label htmlFor="cfg-url">URL fixa para QR Code (opcional — usada se a detecção automática do Windows não estiver ativa)</label>
          <input
            id="cfg-url"
            type="url"
            placeholder="Deixe vazio para usar o IP detectado pelo Windows"
            value={form.publicBaseUrl}
            onChange={(e) => setForm({ ...form, publicBaseUrl: e.target.value })}
          />
        </div>

        <div className="row-wrap" style={{ justifyContent: 'flex-end' }}>
          <button type="button" className="btn btn-secondary" onClick={onClose}>Fechar</button>
          <button type="submit" className="btn btn-primary" disabled={saving}>
            <Save size={16} />
            {saving ? 'Salvando...' : 'Salvar configurações'}
          </button>
        </div>
      </form>
    </dialog>
  );
}
