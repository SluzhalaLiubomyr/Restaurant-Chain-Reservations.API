/** "10%", or "7.50%" for a fractional percent. */
export function formatPercent(value: number): string {
  return `${Number.isInteger(value) ? value : value.toFixed(2)}%`;
}
