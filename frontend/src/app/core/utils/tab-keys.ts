/**
 * The tab an arrow, Home or End key moves to, or null for any other key. The left and right arrows
 * follow what is on screen: in Arabic the next tab is to the left.
 */
export function nextTabIndex(key: string, current: number, count: number, rtl: boolean): number | null {
  if (count === 0 || current < 0) return null;
  const step = (by: number) => (current + by + count) % count;
  switch (key) {
    case 'ArrowRight':
      return step(rtl ? -1 : 1);
    case 'ArrowLeft':
      return step(rtl ? 1 : -1);
    case 'ArrowDown':
      return step(1);
    case 'ArrowUp':
      return step(-1);
    case 'Home':
      return 0;
    case 'End':
      return count - 1;
    default:
      return null;
  }
}
