/** Search key: no diacritics, lower case, no spaces, dashes, dots or slashes. */
export function fold(s) {
  return String(s ?? '')
    .normalize('NFD').replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/[\s\-./]/g, '');
}

const ESC = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };
export function escapeHtml(s) {
  return String(s ?? '').replace(/[&<>"']/g, ch => ESC[ch]);
}

/** Number for display; '–' when missing. Grouping commas, '.' decimals. */
export function formatStat(value, digits = 0, unit = '') {
  if (value === null || value === undefined || typeof value !== 'number' || Number.isNaN(value)) return '–';
  const text = value.toLocaleString('en-US', { minimumFractionDigits: digits, maximumFractionDigits: digits });
  return unit ? `${text} ${unit}` : text;
}
