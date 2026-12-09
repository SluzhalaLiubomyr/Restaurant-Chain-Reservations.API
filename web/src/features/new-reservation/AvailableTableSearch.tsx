import { useState, type ChangeEvent } from 'react';
import {
  Alert,
  Button,
  Center,
  Group,
  Loader,
  NativeSelect,
  NumberInput,
  SegmentedControl,
  Stack,
  Table,
  Text,
} from '@mantine/core';
import { DatePickerInput } from '@mantine/dates';
import { skipToken, useQuery } from '@tanstack/react-query';
import { searchAvailableTables, type AvailableTablesSearch } from '../../api/availability';
import { queryKeys } from '../../api/queryKeys';
import { isApiError } from '../../api/errors';
import type { Restaurant } from '../../api/restaurants';
import { ErrorState } from '../../components/ErrorState';
import {
  bookableDateRange,
  DEFAULT_DURATION_MINUTES,
  formatDate,
  formatDuration,
  isDateInRange,
  MAX_DURATION_MINUTES,
  MIN_DURATION_MINUTES,
  SLOT_STEP_MINUTES,
  startTimeSlots,
  type IsoDate,
  type TimeSlot,
} from '../../lib/time';
import { useKyivNow } from '../../lib/useKyivNow';

export const DURATION_PRESETS = [60, 90, 120, 180] as const;
const CUSTOM = 'custom';
export const MAX_GUESTS = 100;

/** e.g. "19:30", or "01:00 (after midnight)" for a start that belongs to the evening before. */
const slotLabel = (slot: TimeSlot) => (slot.afterMidnight ? `${slot.time} (after midnight)` : slot.time);

const isWhole = (value: number | string, min: number, max: number): value is number =>
  typeof value === 'number' && Number.isInteger(value) && value >= min && value <= max;

type Props = {
  restaurant: Restaurant;
  /** The day to start on, e.g. the day view's day. A day outside the bookable range falls back to the first bookable day. */
  initialDate: IsoDate;
};

/**
 * Step one of booking: date, start time, duration and guests, then the tables that are free for that slot.
 * Changing any input clears the results, so nothing is ever picked from stale availability.
 */
export function AvailableTableSearch({ restaurant, initialDate }: Props) {
  const now = useKyivNow();
  const range = bookableDateRange(now, restaurant);

  const [date, setDate] = useState<IsoDate>(() => (isDateInRange(initialDate, range) ? initialDate : range.minDate));
  /** The chosen start as minutes from midnight of `date`, so it survives a change of day or duration when still valid. */
  const [offset, setOffset] = useState<number | null>(null);
  const [durationChoice, setDurationChoice] = useState<string>(String(DEFAULT_DURATION_MINUTES));
  const [customDuration, setCustomDuration] = useState<number | string>(DEFAULT_DURATION_MINUTES);
  const [guests, setGuests] = useState<number | string>(2);
  const [submitted, setSubmitted] = useState<AvailableTablesSearch | null>(null);

  const duration = durationChoice === CUSTOM ? customDuration : Number(durationChoice);
  const durationValid = isWhole(duration, MIN_DURATION_MINUTES, MAX_DURATION_MINUTES);
  const guestsValid = isWhole(guests, 1, MAX_GUESTS);
  const dateValid = isDateInRange(date, range);

  const slots = startTimeSlots({
    date,
    hours: restaurant,
    durationMinutes: durationValid ? duration : MIN_DURATION_MINUTES,
    now,
  });
  const slot = slots.find((s) => s.offsetMinutes === offset) ?? null;

  const search: AvailableTablesSearch | null =
    dateValid && slot && durationValid && guestsValid
      ? { restaurantId: restaurant.id, startsAt: slot.startsAt, durationMinutes: duration, guests }
      : null;

  /** Every input goes through this, so any change drops the results of the previous search. */
  const edit =
    <T,>(set: (value: T) => void) =>
    (value: T) => {
      set(value);
      setSubmitted(null);
    };

  const tables = useQuery({
    queryKey: submitted ? queryKeys.availableTables(submitted) : ['availability', 'none'],
    queryFn: submitted ? ({ signal }) => searchAvailableTables(submitted, signal) : skipToken,
    // Availability changes as others book: never reuse an older answer.
    staleTime: 0,
    gcTime: 0,
    refetchOnWindowFocus: false,
  });

  const find = () => {
    if (!search) return;
    if (submitted) void tables.refetch();
    else setSubmitted(search);
  };

  const fieldErrors = submitted && isApiError(tables.error) && tables.error.isValidation ? tables.error.fieldErrors : {};
  const fieldError = (...names: string[]) => names.flatMap((n) => fieldErrors[n] ?? []).join(' ') || undefined;
  const hasFieldErrors = Object.keys(fieldErrors).some((k) => ['date', 'time', 'duration', 'guests'].includes(k));

  const slotOptions = [
    { value: '', label: slots.length === 0 ? 'No start times available' : 'Pick a start time', disabled: true },
    ...slots.map((s) => ({
      value: String(s.offsetMinutes),
      label: slotLabel(s),
    })),
  ];

  return (
    <Stack gap="md">
      <Group align="flex-start" gap="md" wrap="wrap">
        <DatePickerInput
          label="Date"
          value={date}
          onChange={edit((value: string | null) => value && setDate(value))}
          minDate={range.minDate}
          maxDate={range.maxDate}
          valueFormat="ddd D MMM YYYY"
          firstDayOfWeek={1}
          ariaLabels={{ previousMonth: 'Previous month', nextMonth: 'Next month' }}
          w={180}
          error={fieldError('date')}
        />
        <NativeSelect
          label="Start time"
          value={slot ? String(slot.offsetMinutes) : ''}
          onChange={edit((event: ChangeEvent<HTMLSelectElement>) =>
            setOffset(event.currentTarget.value === '' ? null : Number(event.currentTarget.value)),
          )}
          data={slotOptions}
          disabled={slots.length === 0}
          description={`Every ${SLOT_STEP_MINUTES} min within opening hours`}
          error={
            fieldError('time') ??
            (slots.length === 0 ? 'No start times left on this day for this duration.' : undefined)
          }
          w={200}
        />
        <NumberInput
          label="Guests"
          value={guests}
          onChange={edit(setGuests)}
          min={1}
          max={MAX_GUESTS}
          allowDecimal={false}
          allowNegative={false}
          error={fieldError('guests') ?? (guestsValid || guests === '' ? undefined : `Enter 1–${MAX_GUESTS} guests.`)}
          w={110}
        />
      </Group>

      <Stack gap={4}>
        <Text size="sm" fw={500} id="duration-label">
          Duration
        </Text>
        <Group gap="md" align="flex-start" wrap="wrap">
          <SegmentedControl
            aria-labelledby="duration-label"
            value={durationChoice}
            onChange={edit(setDurationChoice)}
            data={[
              ...DURATION_PRESETS.map((m) => ({ value: String(m), label: formatDuration(m) })),
              { value: CUSTOM, label: 'Custom' },
            ]}
          />
          {durationChoice === CUSTOM && (
            <NumberInput
              aria-label="Custom duration in minutes"
              value={customDuration}
              onChange={edit(setCustomDuration)}
              min={MIN_DURATION_MINUTES}
              max={MAX_DURATION_MINUTES}
              step={SLOT_STEP_MINUTES}
              allowDecimal={false}
              allowNegative={false}
              clampBehavior="none"
              rightSection={<Text size="xs" c="dimmed">min</Text>}
              rightSectionWidth={40}
              error={
                durationValid
                  ? undefined
                  : `Enter ${MIN_DURATION_MINUTES}–${MAX_DURATION_MINUTES} minutes.`
              }
              w={140}
            />
          )}
        </Group>
        {fieldError('duration') && (
          <Text size="xs" c="red">
            {fieldError('duration')}
          </Text>
        )}
      </Stack>

      <Group>
        <Button onClick={find} disabled={!search} loading={tables.isFetching}>
          Find free tables
        </Button>
      </Group>

      {submitted && (
        <SearchResults
          search={submitted}
          date={date}
          timeLabel={slot ? slotLabel(slot) : submitted.startsAt.slice(11, 16)}
          status={tables.status}
          tables={tables.data}
          error={hasFieldErrors ? null : tables.error}
          onRetry={() => void tables.refetch()}
        />
      )}
    </Stack>
  );
}

function SearchResults({
  search,
  date,
  timeLabel,
  status,
  tables,
  error,
  onRetry,
}: {
  search: AvailableTablesSearch;
  date: IsoDate;
  timeLabel: string;
  status: 'pending' | 'error' | 'success';
  tables: { id: number; number: number; seats: number }[] | undefined;
  error: unknown;
  onRetry: () => void;
}) {
  if (status === 'pending') {
    return (
      <Center py="md">
        <Loader size="sm" aria-label="Searching for free tables" />
      </Center>
    );
  }
  if (status === 'error') {
    if (!error) return null; // shown next to the fields
    return <ErrorState title="Could not search for free tables" error={error} onRetry={onRetry} />;
  }

  const summary = `${formatDate(date)}, ${timeLabel}, ${formatDuration(search.durationMinutes)}, ${search.guests} ${search.guests === 1 ? 'guest' : 'guests'}`;

  if (!tables || tables.length === 0) {
    return (
      <Alert color="yellow" title="No free tables" role="status">
        <Text size="sm">No table is free for {summary}.</Text>
        <Text size="sm">
          The slot may be fully booked, may not fit inside the opening hours, or may be outside the booking window
          (from now up to 30 days ahead). Try another time, a shorter visit or fewer guests.
        </Text>
      </Alert>
    );
  }

  return (
    <Stack gap="xs">
      <Text size="sm" c="dimmed" data-testid="search-summary">
        {tables.length} {tables.length === 1 ? 'table is' : 'tables are'} free for {summary}.
      </Text>
      <Table.ScrollContainer minWidth={240}>
        <Table striped withTableBorder aria-label="Free tables" maw={360}>
          <Table.Thead>
            <Table.Tr>
              <Table.Th>Table</Table.Th>
              <Table.Th>Seats</Table.Th>
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {tables.map((t) => (
              <Table.Tr key={t.id}>
                <Table.Td>Table {t.number}</Table.Td>
                <Table.Td>{t.seats}</Table.Td>
              </Table.Tr>
            ))}
          </Table.Tbody>
        </Table>
      </Table.ScrollContainer>
    </Stack>
  );
}
