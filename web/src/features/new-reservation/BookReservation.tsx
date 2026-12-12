import { useState } from 'react';
import { Button, Card, Group, NumberInput, Stack, Title } from '@mantine/core';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router';
import type { Customer } from '../../api/customers';
import { createReservation, type NewReservation } from '../../api/reservations';
import type { Restaurant } from '../../api/restaurants';
import { queryKeys } from '../../api/queryKeys';
import { isApiError } from '../../api/errors';
import { notifyError, notifySuccess } from '../../components/notifyError';
import type { TableSelection } from './AvailableTableSearch';
import { BookingSummary } from './BookingSummary';
import { CustomerPicker } from './CustomerPicker';

/** Request fields that have an input on this step; 400 errors for any other field go into the notification. */
const INLINE_FIELDS = ['customerId', 'guestCount'] as const;

const isWhole = (value: number | string, min: number, max: number): value is number =>
  typeof value === 'number' && Number.isInteger(value) && value >= min && value <= max;

type Props = {
  restaurant: Restaurant;
  /** The table chosen in step one, with the search it came from. */
  selection: TableSelection;
  customer: Customer | null;
  onCustomerChange: (customer: Customer | null) => void;
  /** Called after a 409: the table was taken meanwhile, so the choice is dropped and availability refreshed. */
  onTableTaken: () => void;
};

/**
 * Steps two and three of booking: the customer and guest count for the chosen table, then a summary and Book.
 * Success opens the new reservation's card.
 */
export function BookReservation({ restaurant, selection, customer, onCustomerChange, onTableTaken }: Props) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const seats = selection.table.seats;
  const [guests, setGuests] = useState<number | string>(Math.min(selection.search.guests, seats));

  const booking = useMutation({
    mutationFn: (body: NewReservation) => createReservation(body),
    onSuccess: (created) => {
      queryClient.setQueryData(queryKeys.reservation(created.id), created);
      notifySuccess(`Reservation booked: table ${created.tableNumber} for ${created.customerName}.`);
      void navigate(`/reservations/${created.id}`);
    },
    onError: (error) => {
      const title = 'Could not book the reservation';
      if (isApiError(error) && error.isConflict) {
        notifyError(error, {
          title,
          conflictMessage: `Table ${selection.table.number} was just taken by another booking. Free tables have been refreshed; pick another one.`,
        });
        onTableTaken();
        return;
      }
      if (isApiError(error) && error.isValidation) {
        const other = Object.entries(error.fieldErrors)
          .filter(([field]) => !(INLINE_FIELDS as readonly string[]).includes(field))
          .flatMap(([, messages]) => messages);
        if (other.length > 0) notifyError(error, { title, message: other.join(' ') });
        else if (Object.keys(error.fieldErrors).length === 0) notifyError(error, { title });
        return;
      }
      notifyError(error, { title });
    },
    onSettled: () => {
      // A booking (or a refusal because the slot is gone) changes the day's list.
      void queryClient.invalidateQueries({ queryKey: queryKeys.reservationLists() });
    },
  });

  const fieldErrors = isApiError(booking.error) && booking.error.isValidation ? booking.error.fieldErrors : {};
  const fieldError = (name: (typeof INLINE_FIELDS)[number]) => fieldErrors[name]?.join(' ') || undefined;

  const guestsValid = isWhole(guests, 1, seats);
  const busy = booking.isPending;

  /** Any edit makes the previous refusal stale. */
  const edit =
    <T,>(set: (value: T) => void) =>
    (value: T) => {
      set(value);
      if (booking.isError) booking.reset();
    };

  const book = () => {
    if (busy || !customer || !guestsValid) return;
    booking.mutate({
      customerId: customer.id,
      tableId: selection.table.id,
      startsAt: selection.search.startsAt,
      durationMinutes: selection.search.durationMinutes,
      guestCount: guests,
    });
  };

  return (
    <>
      <Card withBorder padding="lg">
        <Stack gap="sm">
          <Title order={3} size="h4">
            2. Customer and guests
          </Title>
          <CustomerPicker
            value={customer}
            onChange={edit(onCustomerChange)}
            error={fieldError('customerId')}
            disabled={busy}
          />
          <NumberInput
            label="Guests"
            description={`Table ${selection.table.number} seats up to ${seats}`}
            value={guests}
            onChange={edit(setGuests)}
            min={1}
            max={seats}
            clampBehavior="strict"
            allowDecimal={false}
            allowNegative={false}
            disabled={busy}
            error={fieldError('guestCount') ?? (guestsValid || guests === '' ? undefined : `Enter 1–${seats} guests.`)}
            w={200}
          />
        </Stack>
      </Card>

      {customer && guestsValid && (
        <Card withBorder padding="lg">
          <Stack gap="sm">
            <Title order={3} size="h4">
              3. Check and book
            </Title>
            <BookingSummary restaurant={restaurant} selection={selection} customer={customer} guests={guests} />
            <Group>
              <Button onClick={book} loading={busy}>
                Book reservation
              </Button>
            </Group>
          </Stack>
        </Card>
      )}
    </>
  );
}
