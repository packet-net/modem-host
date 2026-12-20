# Packet.ModemHost

The modem-neutral host interface for packet radio modems in .NET: the types a packet host uses to talk to a modem, with nothing about OFDM-FM, AX.25, audio or KISS in them.

It is meant to replace KISS as the way a host talks to a modem, with KISS behind it as a compatibility shim.

The interface is `IPacketModem`: `Capabilities`, `NowSeconds`, `SetIdentity`, `Send`, `Cancel`, `Snapshot` and the events a modem raises. `ModemCapabilities` says what a modem can honestly do: every field is false by default, `AdaptiveModem` has all fields true and `PlainModem` has all fields false. A KISS TNC behind the interface reports `PlainModem`, with `ExactTransmitted` true only when the TNC supports ACKMODE; it accepts and ignores addresses and raises one configured `LinkState` for an address the first time the host sends to it.

A modem whose link to its hardware can go away may also implement `IModemLifetime` (`IsClosed`, `Closed`), raised once after its waiting datagrams have dropped with `LinkClosed`; a host finds it with `is`.

The contract a modem keeps, the threading rules and what a host may rely on when a capability is false are in [docs/contract.md](docs/contract.md).

The draft wire protocol for carrying this contract between a host and a modem, MHI (Modem Host Interface), is in [docs/wire-format.md](docs/wire-format.md): the standard-track architecture, the version 2 baseline encoding and the open questions before a standard can freeze. Device profiles (framing, mode identifiers, metadata and configuration keys) live with their implementations, not in the core protocol.

Pre-release: the API is still settling (see [docs/versioning.md](docs/versioning.md)).
