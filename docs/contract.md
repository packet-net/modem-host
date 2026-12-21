# The modem host contract

`IPacketModem` is how a packet host talks to a modem. This document says what a modem must keep and what a host may rely on. The public surface is locked by the approval snapshot in `tests/Packet.ModemHost.Tests/PublicApi.approved.txt`; the version policy is in `docs/versioning.md`.

## Threads

- `NowSeconds` is the modem's clock, in seconds. Every time in an event is on it.
- A modem accepts `SetIdentity`, `Send`, `Cancel` and `Snapshot` from any thread, outside its own event handlers, and serialises them itself.
- A modem may raise events on its own thread, with its own lock held.
- A handler returns promptly, must not block on another thread that calls the modem, and copies any memory it keeps: `ReceivedEvent.Datagram` is valid only during the call. It calls nothing on the modem except `NowSeconds`, and `IsClosed` on a modem that has it.
- `NowSeconds` must be safe to call from inside a handler while the modem's lock is held, and raises nothing.
- Handlers of one event run in subscription order. The host subscribes before it sends.
- A modem may raise events before a host call returns.

## Datagram outcomes

- A datagram refused by `Send` (any result other than `SendResult.Accepted`) is not queued and gets no `Transmitted` or `Dropped` event.
- Addresses with the same `Key` are one station to every modem: a key-only address reaches the station first sent to by its full address, and events about it carry the first address the host gave.
- Every datagram `Send` accepts ends in exactly one `TransmittedEvent` or one `DroppedEvent`, never both and never twice. Both carry the datagram's `HostTag`; `Transmitted` carries its `Address` too. When the modem closes, because its link went or the host closed or disposed it, every datagram still waiting ends in `DroppedEvent` with `DropReason.LinkClosed`; an active burst may finish during graceful close. If the transport is lost before its outcome reaches the adapter, the adapter reports LinkClosed for the unresolved send. Every terminal outcome precedes Closed on modems that implement lifetime notifications.
- A datagram already in a burst cannot be recalled. `Cancel` reaches only datagrams still queued and raises `Dropped` with `DropReason.Cancelled` for each one it removes.

## Capabilities

`ModemCapabilities` says what a modem does. Every field is false unless the modem sets it. A host branches on the fields it needs.

| Field | When true | When false: what a host may rely on |
| --- | --- | --- |
| `Adaptive` | Rate, format and room change per address, and `LinkState` describes a real path. | Rate, format and room do not change per address, and `LinkState` is not a measured path. A fixed answer from configuration is marked `LinkKnowledge.Configured`: `LinkState` raises it once for an address the first time the host sends to it, and `Snapshot` gives the same answer for every address sent to. |
| `ExactTransmitted` | `Transmitted` is raised when the burst has left the transmitter. | `Transmitted` is raised on write and is approximate: it may come before the burst leaves, and its time and airtime are estimates. |
| `Cancel` | `Cancel` removes queued datagrams that have not gone into a burst, raises `Dropped` with `DropReason.Cancelled` for each, and returns the count. | Both `Cancel` calls return 0, remove nothing and raise nothing. |
| `ChannelBusy` | `ChannelBusy` is raised when the channel becomes busy or clear. | `ChannelBusy` is never raised; a host must not rely on it. |
| `ReceivingBracket` | `Receiving` and `BurstFinished` bracket each received burst: one `Receiving`, the burst's `Received` datagrams, one `BurstFinished` with the same `From`. | Neither `Receiving` nor `BurstFinished` is raised. `Received` datagrams still arrive. |
| `ReplyWait` | The reply wait figures on `TransmittedEvent` and `LinkStateEvent` are filled. | The reply wait figures on `TransmittedEvent` are zero and not to be used; those on `LinkStateEvent` are null. The `TransmittedEvent` figures are non-nullable at 0.1.0 and will be nullable at the next breaking version. |
| `PathReport` | `reportWanted` is carried and `PathReport` is raised. | `reportWanted` is ignored and `PathReport` is never raised. |
| `BurstNotDecoded` | `BurstNotDecoded` is raised. | `BurstNotDecoded` is never raised. |
| `Congestion` | `Congestion` is raised when a queue fills and when it drains. | `Congestion` is never raised; a host must not wait for it. |
| `Occupancy` | `ChannelOccupancyReported` is raised. | `ChannelOccupancyReported` is never raised. |
| `ExpeditedFirstSlot` | An expedited datagram can use the priority slot on air. | An expedited datagram is not given the priority slot on air. The modem may move it ahead of ordinary ones in its own queue; it need not, and a host may send everything as ordinary. |
| `SenderAddress` | `Received` says who sent the datagram (`From`) and whom it was for (`For`, when not for this station), with `Addressing`. | `ReceivedEvent.From` and `ReceivedEvent.For` are null, and `ReceivedEvent.Addressing` is `Addressing.Unknown`. |
| `Quality` | `Received` carries a quality figure in `QualityDb`. | `ReceivedEvent.QualityDb` is null. |

## A modem that has closed

`IModemLifetime` is optional. A host looks for it with `is`; a modem that does not implement it never says it has closed, and a host must not wait for it.

- `IsClosed` is false until the modem closes, whether its link went or the host closed or disposed it.
- On closing, every datagram still waiting ends in `DroppedEvent` with `DropReason.LinkClosed`, then `Closed` is raised once, on the modem's thread. Nothing follows it: no event of any kind, and `Closed` is not raised again.
- `IsClosed` is already true when `Closed` is raised, so a handler may read it.
- A modem with nothing waiting still raises `Closed`. This is what tells a host that its link has gone when nothing is queued.
- The handler follows the rules under Threads: it returns promptly and calls nothing on the modem except `NowSeconds` and `IsClosed`.

## A KISS TNC behind the interface

A KISS shim reports `PlainModem`, with `ExactTransmitted` true only when the TNC supports ACKMODE. ACKMODE is one choice for the whole modem, not per datagram: it is what makes `ExactTransmitted` honest. With ACKMODE, `Transmitted` follows the TNC's echo; without it, `Transmitted` is raised on write and is approximate.

- `Send` accepts and ignores `to` and `from` (the AX.25 frame carries its own addresses), ignores `reportWanted`, and may move an expedited datagram ahead of ordinary ones in its own queue.
- `Cancel` returns 0.
- `SetIdentity` checks and keeps the callsign; the TNC identifies or does not.
- `LinkState` is raised once with `LinkKnowledge.Configured` for an address the first time the host sends to it; `Snapshot` gives the same answer. `RecommendedRateBitsPerSecond` is null: a plain modem recommends nothing.
- `Receiving`, `BurstFinished`, `ChannelBusy`, `PathReport`, `BurstNotDecoded`, `Congestion` and `ChannelOccupancyReported` are never raised.
- `Received` carries a whole AX.25 frame with protocol `0x00` (`LinkProtocol.Ax25Frame`), `Addressing.Unknown`, null `From`, null `For` and null `QualityDb`.

## Not in the interface

- A `Send` that names a format: a bench feature of one modem, kept beside the interface on that modem.
- `ModemSentEvent` and `ModemSentKind`: one modem's own burst kinds (announcement, clash, sounding, calibration).
- `IdentifiedEvent`: it carries one modem's identification capability number.
- `TransmitRequestEvent`, `WithdrawRequestEvent`, `IdentificationDueEvent`, `SenderKeyUp`, `ChannelOccupancySnapshot`, `TraceEvent` and `TraceLevel`: the audio side and diagnostics of one modem, not the packet host's side. Channel occupancy reaches the host as `ChannelOccupancyReported`.
- Morse identification, the identification note and notices: the host's policy, not the modem.
- `LinkTuner`, `LinkView`, `Tuning` and the `ReplyWait` arithmetic: one modem's arithmetic. The generic reply wait figures are on the events.
- Sample counts and sample rates: sound card terms; `NowSeconds` is the modem's clock.
- A KISS TNC's channel access parameters (persistence, slot time, TX delay, TX tail, full duplex): the shim's own members, not the interface's.
- A wire format: this package is the in-process C# interface. The separate [MHI wire draft](wire-format.md) specifies the byte-stream encoding.
