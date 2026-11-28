// Datumi su stringovi oblika YYYY-MM-DD, pa se mogu porediti kao tekst.
const toDay = (value) => (value ? String(value).split('T')[0] : '');

const toDisplay = (day) => {
    const [y, m, d] = day.split('-');
    return `${d}.${m}.${y}`;
};

// Vraća { min, max } za atribute date inputa (prazni stringovi ako plan još nije učitan).
export const getPlanRange = (plan) => ({
    min: toDay(plan?.startDate),
    max: toDay(plan?.endDate),
});

// Za troškove: datum smije biti prije početka putovanja (karta, smještaj), ali ne poslije kraja.
export const checkNotAfterPlanEnd = (plan, date) => {
    const { max } = getPlanRange(plan);
    if (!max || !date) return null;
    return toDay(date) > max
        ? `Datum troška ne može biti poslije kraja putovanja (${toDisplay(max)}).`
        : null;
};

// Vraća poruku greške ako je bilo koji od datuma van perioda putovanja, inače null.
export const checkInPlanRange = (plan, ...dates) => {
    const { min, max } = getPlanRange(plan);
    if (!min || !max) return null;
    const outside = dates.filter(Boolean).some(d => toDay(d) < min || toDay(d) > max);
    return outside
        ? `Datum mora biti unutar perioda putovanja (${toDisplay(min)} - ${toDisplay(max)}).`
        : null;
};
