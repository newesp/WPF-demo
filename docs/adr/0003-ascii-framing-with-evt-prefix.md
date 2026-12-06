# Line-Delimited ASCII Protocol with Distinct `EVT` Prefix and Per-Device Serialization

The TCP wire protocol uses newline-delimited UTF-8 ASCII frames (`OK ...`, `ERR ...`, `EVT ...`) without numeric sequence IDs, paired with a per-device in-flight semaphore (`SemaphoreSlim(1, 1)`) on the client. This keeps the Live Protocol Log immediately readable during demos (mirroring Extron SIS and Biamp TTP text protocols) while ensuring unsolicited telemetry (`EVT ...`) can never falsely resolve a pending command ACK.

## Considered Options

- **JSON with Correlation IDs**: Supports multiplexed in-flight commands on one socket, but adds wire verbosity that obscures raw command readability and diverges from real AV serial-over-IP protocols.
- **Unprefixed Telemetry (e.g., `TEMP:45C`)**: Shorter, but forces fragile regex heuristics on the client to distinguish unsolicited pushes from command responses.
