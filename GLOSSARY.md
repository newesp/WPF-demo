# Smart Meeting Room Control System

A touch-panel AV control system for a corporate meeting or war room, coordinating display hardware, signal routing, audio processing, and one-click room presets.

## Language

**Room**:
A physical meeting or war room managed by the control system, containing a fixed set of **Device**s and a collection of **Scenario**s.
_Avoid_: Zone, Space, Hall

**Device**:
An individually addressable AV hardware unit inside a **Room**—specifically a **Projector**, **VideoWall**, **MatrixSwitcher**, or **AudioDsp**—that accepts control commands and reports its operational state.
_Avoid_: Equipment, Node, Endpoint

**Projector**:
A **Device** that projects video onto a screen and reports power state and lamp temperature **Telemetry**.
_Avoid_: Beamer, Display1

**VideoWall**:
A **Device** consisting of a multi-panel display array that reports power state and panel temperature **Telemetry**.
_Avoid_: TV, Monitor, Display2

**MatrixSwitcher**:
A **Device** that routes video signals from any **Input Source** to any **Output Display**.
_Avoid_: Router, Hub, Switch

**AudioDsp**:
A **Device** that manages room audio output volume and microphone mute state.
_Avoid_: Mixer, Amplifier, SoundCard

**Input Source**:
A video signal origin (such as a laptop feed or conference camera) connected to a **MatrixSwitcher** input.
_Avoid_: Channel, Feed, Signal

**Output Display**:
A visual destination (**Projector** or **VideoWall**) connected to a **MatrixSwitcher** output.
_Avoid_: Screen, Target, Monitor

**Route**:
An active signal mapping inside a **MatrixSwitcher** that connects one **Input Source** to one **Output Display**.
_Avoid_: Link, Binding, Connection

**Scenario**:
A named one-click preset for a **Room** made of an ordered list of **Macro Step**s that bring multiple **Device**s to a target state; may be built-in or user-created from a room state snapshot.
_Avoid_: Mode, Scene, Profile, Preset

**Macro Step**:
A single control instruction targeting one **Device** within a **Scenario**.
_Avoid_: Action, CommandItem, Task

**Telemetry**:
Unsolicited periodic or fault-driven status readings (such as temperature) pushed by a **Device** independent of control commands.
_Avoid_: Heartbeat, Metric, Ping
