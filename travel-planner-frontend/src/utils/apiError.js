// ID zahtjeva koji dodjeljuje API Gateway (X-Correlation-Id). Po njemu se u Kibani pronalaze
// svi audit događaji tog zahtjeva kroz sve servise: CorrelationId : "<id>".
export function getCorrelationId(err) {
    return err?.response?.headers?.['x-correlation-id'] ?? null;
}

function baseMessage(err, fallback) {
    const data = err?.response?.data;
    if (data) {
        if (typeof data === 'string' && data.length < 200) return data;
        if (data.message) return data.message;
        if (data.errors && typeof data.errors === 'object') {
            const first = Object.values(data.errors).flat()[0];
            if (first) return first;
        }
        if (data.title) return data.title;
    }
    return fallback;
}

export function getErrorMessage(err, fallback) {
    const message = baseMessage(err, fallback);
    const status = err?.response?.status;
    const id = getCorrelationId(err);
    // Kod greške se prikazuje samo za greške servera, da ga korisnik može prijaviti administratoru.
    if (id && status >= 500) return `${message} (kod greške: ${id})`;
    return message;
}
