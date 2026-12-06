# Pessimistic ACK-Based UI State Synchronization

Control actions in the WPF panel do not immediately commit to their target UI state; instead, the control enters a `Pending` state until the target device returns an explicit `OK` ACK over TCP, and reverts with an error indicator on `ERR` or timeout. In physical AV control systems, optimistic updates cause dangerous UI-to-hardware drift when a projector is warming up, busy, or disconnected.

## Consequences

- Every controllable device property tracks both confirmed device state and in-flight command status.
- Continuous controls (such as the volume slider) require throttling and a separate confirmed-state indicator so pessimistic updates do not fight user drag gestures.
- Unsolicited device telemetry must be framed distinctly from command ACKs so background readings cannot falsely resolve an in-flight command.
