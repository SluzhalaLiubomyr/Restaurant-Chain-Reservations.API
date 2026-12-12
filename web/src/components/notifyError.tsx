import { Stack, Text } from '@mantine/core';
import { notifications } from '@mantine/notifications';
import { describeError, isApiError } from '../api/errors';

/**
 * Shows a failed change as a notification, following the error contract: the 422 detail as is,
 * a situation-specific text for 409 (`conflictMessage`), a generic text for network and 5xx errors,
 * and the traceId in small print.
 */
export function notifyError(
  error: unknown,
  options: { title?: string; conflictMessage?: string; /** Replaces the text derived from the error. */ message?: string } = {},
) {
  const conflict = isApiError(error) && error.isConflict;
  const message =
    options.message ?? (conflict && options.conflictMessage ? options.conflictMessage : describeError(error));
  const traceId = isApiError(error) ? error.traceId : undefined;
  notifications.show({
    color: conflict ? 'orange' : 'red',
    title: options.title ?? 'Something went wrong',
    message: (
      <Stack gap={4}>
        <Text size="sm">{message}</Text>
        {traceId && (
          <Text size="xs" c="dimmed">
            Trace id: {traceId}
          </Text>
        )}
      </Stack>
    ),
  });
}

export function notifySuccess(message: string) {
  notifications.show({ color: 'teal', message });
}
