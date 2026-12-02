// Vraća poruku greške iz odgovora servera. Naši kontroleri šalju { message },
// a ASP.NET validacija vraća { title, errors: { Polje: ["poruka"] } }.
export function getErrorMessage(err, fallback) {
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
