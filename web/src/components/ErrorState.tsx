import { Alert, Button, Stack, Text } from '@mantine/core';
import { describeError, isApiError } from '../api/errors';

/** Inline error for a failed load: a readable message, a retry button and the traceId in small print. */
export function ErrorState({
  error,
  onRetry,
  title = 'Could not load data',
}: {
  error: unknown;
  onRetry?: () => void;
  title?: string;
}) {
  const traceId = isApiError(error) ? error.traceId : undefined;
  return (
    <Alert color="red" title={title} role="alert">
      <Stack gap="xs" align="flex-start">
        <Text size="sm">{describeError(error)}</Text>
        {traceId && (
          <Text size="xs" c="dimmed">
            Trace id: {traceId}
          </Text>
        )}
        {onRetry && (
          <Button size="xs" variant="light" color="red" onClick={onRetry}>
            Retry
          </Button>
        )}
      </Stack>
    </Alert>
  );
}
