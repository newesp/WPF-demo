# Cross-Device Parallel Macro Execution & Bounded Channel Log Pipeline

Scenario macros dispatch across distinct devices concurrently (`Task.WhenAll` grouped by `DeviceCode`) while preserving strict sequential execution within each device, and high-frequency socket log frames flow through a bounded Producer-Consumer `Channel<ProtocolLogEntry>` (`DropOldest`, 50ms batch flush) before touching the WPF `Dispatcher`. This keeps a single slow or timed-out device from stalling healthy devices in the same scenario and eliminates per-frame UI thread marshal overhead during bursts, without spawning raw `Thread` instances for I/O-bound work.

## Considered Options

- **Sequential Macro Loop + Per-Frame `Dispatcher.InvokeAsync`**: Simpler, but a single 2000ms device timeout blocks all subsequent devices in the macro and every socket frame triggers a UI thread context switch.
- **Dedicated OS `Thread` per Device**: Unnecessary thread stack overhead for async socket I/O that .NET 8 `Task` + `Channel<T>` already schedules efficiently on the ThreadPool.
