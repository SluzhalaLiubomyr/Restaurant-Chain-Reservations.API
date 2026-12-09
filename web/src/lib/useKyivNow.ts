import { useEffect, useState } from 'react';
import { nowInKyiv, type LocalDateTime } from './time';

/**
 * The current Kyiv wall-clock time, refreshed every `intervalMs`, so time-gated UI
 * (e.g. "Cancel" before the start, "No-show" after it) changes while the page stays open.
 */
export function useKyivNow(intervalMs = 15_000): LocalDateTime {
  const [now, setNow] = useState(() => nowInKyiv());
  useEffect(() => {
    const id = setInterval(() => setNow(nowInKyiv()), intervalMs);
    return () => clearInterval(id);
  }, [intervalMs]);
  return now;
}
