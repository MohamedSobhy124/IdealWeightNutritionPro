const DAY_MS = 86_400_000;

/** The day of a stored date, as a date field shows it. */
export function toDateInput(iso: string): string {
  return iso.slice(0, 10);
}

/** The date here, not in London: after midnight those differ. Months and days are added to it. */
export function localDateInput(months = 0, days = 0): string {
  const now = new Date();
  return toDateInput(new Date(Date.UTC(now.getFullYear(), now.getMonth() + months, now.getDate() + days)).toISOString());
}

export function addDays(date: string, days: number): string {
  return toDateInput(new Date(Date.parse(date) + days * DAY_MS).toISOString());
}

/** Days from the first to the last, both included; below 1 when they are the wrong way round. Null while one is empty. */
export function daysBetween(start: string, end: string): number | null {
  return start && end ? Math.round((Date.parse(end) - Date.parse(start)) / DAY_MS) + 1 : null;
}

export function endsBeforeStart(start: string, end: string): boolean {
  return (daysBetween(start, end) ?? 1) < 1;
}
