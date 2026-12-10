import { useState, useCallback } from 'react';

// Zamjena za window.confirm: isti izgled kao ostali modali u aplikaciji.
// Upotreba: const { confirm, confirmDialog } = useConfirm();
//           if (!(await confirm('Obrisati aktivnost?'))) return;   ...   {confirmDialog} u JSX-u
export function useConfirm() {
    const [state, setState] = useState(null);

    const confirm = useCallback((message, confirmLabel = 'Obriši') =>
        new Promise(resolve => setState({ message, confirmLabel, resolve })), []);

    const close = (result) => {
        state?.resolve(result);
        setState(null);
    };

    const confirmDialog = state && (
        <div className="modal-overlay" onClick={() => close(false)}>
            <div className="modal" style={{ maxWidth: '420px' }} onClick={e => e.stopPropagation()}>
                <div className="modal-header">
                    <h2>Potvrda</h2>
                </div>
                <p style={{ margin: 0, color: 'var(--text)', lineHeight: 1.5 }}>{state.message}</p>
                <div className="modal-footer">
                    <button type="button" className="btn-secondary" onClick={() => close(false)}>Otkaži</button>
                    <button type="button" className="btn-primary" autoFocus onClick={() => close(true)}>{state.confirmLabel}</button>
                </div>
            </div>
        </div>
    );

    return { confirm, confirmDialog };
}
