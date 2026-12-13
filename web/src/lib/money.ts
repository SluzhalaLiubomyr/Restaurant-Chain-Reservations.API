const uah = new Intl.NumberFormat('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2, useGrouping: true });

/**
 * An amount in UAH with two decimals, e.g. "1,234.50 UAH". Only formats: amounts always come from
 * the server and are never computed on the client.
 */
export function formatUah(amount: number): string {
  return `${uah.format(amount)} UAH`;
}
