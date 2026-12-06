# Per-Device TCP Listeners in a Single Console Simulator

Each simulated AV device (Projector, VideoWall, MatrixSwitcher, AudioDsp) listens on its own dedicated TCP port (e.g., `127.0.0.1:5001`–`5004`) inside a single Console simulator process, and the WPF client maintains an independent TCP connection per device. This mirrors real-world AV installations where each hardware unit has its own IP/port configured in the room profile, exercises concurrent socket management in the WPF client, and keeps startup to a single simulator process for interview demos.

## Considered Options

- **Single Gateway Port**: One TCP listener with device-ID prefixes in each command. Simpler socket bookkeeping, but hides per-device connection lifecycle, independent disconnects, and the Web API's per-device host/port configuration.
