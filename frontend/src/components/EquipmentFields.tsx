import { Plus, Trash2 } from 'lucide-react';
import type { EquipmentData } from '../types';

interface EquipmentFieldsProps {
  idPrefix: string;
  value: EquipmentData;
  onChange: (next: EquipmentData) => void;
  allowExtras?: boolean;
  compact?: boolean;
}

export function EquipmentFields({
  idPrefix,
  value,
  onChange,
  allowExtras = false,
  compact = false
}: EquipmentFieldsProps) {
  const updateField = <K extends keyof EquipmentData>(key: K, fieldVal: EquipmentData[K]) => {
    onChange({ ...value, [key]: fieldVal });
  };

  const addExtraRow = () => {
    onChange({
      ...value,
      extras: [...(value.extras ?? []), { numeroSerie: '', patrimonio: '' }]
    });
  };

  const updateExtra = (index: number, field: 'numeroSerie' | 'patrimonio', val: string) => {
    const nextExtras = [...(value.extras ?? [])];
    nextExtras[index] = { ...nextExtras[index], [field]: val };
    onChange({ ...value, extras: nextExtras });
  };

  const removeExtra = (index: number) => {
    const nextExtras = (value.extras ?? []).filter((_, idx) => idx !== index);
    onChange({ ...value, extras: nextExtras });
  };

  return (
    <div className="stack-sm">
      <div className="grid-2">
        <div className="field">
          <label htmlFor={`${idPrefix}-desc`}>Descrição / Modelo</label>
          <input
            id={`${idPrefix}-desc`}
            type="text"
            placeholder="Ex.: LENOVO E14"
            value={value.descricao}
            onChange={(e) => updateField('descricao', e.target.value)}
          />
        </div>
        <div className="field">
          <label htmlFor={`${idPrefix}-itens`}>Itens</label>
          <input
            id={`${idPrefix}-itens`}
            type="text"
            placeholder="NOTEBOOK, CARREGADOR"
            value={value.itens}
            onChange={(e) => updateField('itens', e.target.value)}
          />
        </div>
      </div>

      <div className="grid-2">
        <div className="field">
          <label htmlFor={`${idPrefix}-serie`}>Número de Série</label>
          <input
            id={`${idPrefix}-serie`}
            type="text"
            placeholder="Ex.: PE0C0WD2"
            value={value.numeroSerie}
            onChange={(e) => updateField('numeroSerie', e.target.value)}
          />
        </div>
        <div className="field">
          <label htmlFor={`${idPrefix}-patrimonio`}>Patrimônio</label>
          <input
            id={`${idPrefix}-patrimonio`}
            type="text"
            placeholder="Ex.: 026423"
            value={value.patrimonio}
            onChange={(e) => updateField('patrimonio', e.target.value)}
          />
        </div>
      </div>

      {!compact && (
        <div className="grid-2">
          <div className="field">
            <label htmlFor={`${idPrefix}-qtd`}>Quantidade</label>
            <input
              id={`${idPrefix}-qtd`}
              type="text"
              placeholder="2"
              value={value.quantidade}
              onChange={(e) => updateField('quantidade', e.target.value)}
            />
          </div>
          <div className="field">
            <label htmlFor={`${idPrefix}-config`}>Configuração (opcional)</label>
            <input
              id={`${idPrefix}-config`}
              type="text"
              placeholder="Ex.: i5 / 16GB / 256GB SSD"
              value={value.configuracao}
              onChange={(e) => updateField('configuracao', e.target.value)}
            />
          </div>
        </div>
      )}

      {allowExtras && (
        <div className="stack-sm">
          {(value.extras ?? []).map((row, idx) => (
            <div key={idx} className="row-wrap" style={{ alignItems: 'flex-end' }}>
              <div className="field" style={{ flex: 1, minWidth: 140 }}>
                <label htmlFor={`${idPrefix}-extra-serie-${idx}`}>Série adicional #{idx + 2}</label>
                <input
                  id={`${idPrefix}-extra-serie-${idx}`}
                  type="text"
                  value={row.numeroSerie}
                  onChange={(e) => updateExtra(idx, 'numeroSerie', e.target.value)}
                />
              </div>
              <div className="field" style={{ flex: 1, minWidth: 140 }}>
                <label htmlFor={`${idPrefix}-extra-pat-${idx}`}>Patrimônio adicional #{idx + 2}</label>
                <input
                  id={`${idPrefix}-extra-pat-${idx}`}
                  type="text"
                  value={row.patrimonio}
                  onChange={(e) => updateExtra(idx, 'patrimonio', e.target.value)}
                />
              </div>
              <button
                type="button"
                className="btn btn-danger btn-sm"
                onClick={() => removeExtra(idx)}
                aria-label="Remover linha adicional"
              >
                <Trash2 size={16} />
              </button>
            </div>
          ))}
          <div>
            <button type="button" className="btn btn-secondary btn-sm" onClick={addExtraRow}>
              <Plus size={16} />
              Adicionar outro equipamento na tabela
            </button>
          </div>
        </div>
      )}
    </div>
  );
}
