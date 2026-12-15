# Packet.ModemHost

The modem-neutral host interface for packet radio modems in .NET: the types a packet host uses to talk to a modem, with nothing about OFDM-FM, AX.25, audio or KISS in them.

It is meant to replace KISS as the way a host talks to a modem, with KISS behind it as a compatibility shim.

Pre-release: the API is still settling (see [docs/versioning.md](docs/versioning.md)).
