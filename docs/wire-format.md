# MHI wire protocol: standard-track draft

Status: **standard-track draft, not yet a published standard.** MHI (the
Modem Host Interface) is the concept: a global replacement for KISS that
carries the `Packet.ModemHost` contract. Part I records the required
standard-track architecture and mandatory semantics. Part II specifies
the current draft wire encoding implemented by the NinoTNC reference
profile (fixed and adaptive firmware images and the Python host tools in
`M0LTE/ninotnc-mhi`) and adopted by other implementations; device and
profile values live in each device profile, not in this core document.
The prototype implements the layer separation, mandatory lifetime handling,
contract-only capability bits, separate protocol feature negotiation and
payload/protocol-byte boundary, but final framing, flow control, error
responses, registries and authentication remain open standard-track
items. The wire encoding is experimental and may change during prototyping,
including changes that require updating hosts and firmware together.
Keep the wire version field at `1` during this prototyping period.

All multi-byte integers are little-endian. "Request" means host to modem;
response and event mean modem to host.

## Part I: standard-track target

### 1. Layering

1. **Transport profile:** framing, resynchronisation, error detection,
   transport addressing and optional flow/security for a carrier such as
   serial UART, USB CDC, TCP stream or Unix socket. The current 57600
   8N1 serial setting is a profile default, not a core requirement.
2. **Session and lifecycle:** version negotiation, reliable
   request/response delivery, flow control, heartbeat/lease, close,
   transport loss and reconnect.
3. **Packet.ModemHost operations and events:** identity, send, cancel,
   snapshot, close, transmitted/dropped/received/link state/channel busy/
   congestion/occupancy. Datagrams, link addresses and the `protocol`
   byte are opaque at this boundary.
4. **Optional extension framework:** metadata, management/configuration,
   authentication and other optional services, negotiated separately
   from `ModemCapabilities`.
5. **Device and mode profiles:** payload framing and coding, mode/format
   identifiers, device metadata keys, bootloader mechanisms and timing
   defaults. The NinoTNC profile is one example, documented in the
   NinoTNC repository (`M0LTE/ninotnc-mhi`, `docs/ninotnc-profile.md`).

### 2. Mandatory core semantics

- **Payload neutrality:** a host datagram is an opaque byte string, a
  link address is opaque, and the `protocol` byte is carried unchanged
  end to end without modem filtering or interpretation. The core must
  not require AX.25 frames, callsigns, SSIDs, PID bytes, HDLC or AX.25
  FCS. AX.25-shaped payloads are a property of specific mode profiles.
- **Lifetime and outcomes (mandatory core):** every accepted datagram
  ends in exactly one `Transmitted` or `Dropped`. Closing or losing a
  link drops all pending datagrams with `DropReason.LinkClosed` and then
  emits `Closed` once, with nothing after it. Host adapters expose this
  as the contract's optional `IModemLifetime` interface; there is no
  `Closed/Lifetime` capability bit because support is mandatory at the
  wire level.
- **Session reset and reconnect:** a host-initiated new session must
  account for accepted work from the old session (deliver
  `Dropped(LinkClosed)`/`Closed`, or use an explicit acknowledged reset
  transaction), not silently discard it while the host is still
  connected. On transport loss or lease expiry, the host-side adapter
  marks pending work `Dropped(LinkClosed)` and raises `Closed`; the
  modem clears stale session state so a reconnect starts clean.
- **Capabilities are contract-only:** `ModemCapabilities` bits describe
  Packet.ModemHost behaviour (Adaptive, Cancel, Quality, PathReport and
  so on). Optional protocol services such as metadata, configuration or
  authentication are negotiated in a separate feature/extension word or
  extension list. Unknown optional extensions are ignored safely;
  unknown mandatory extensions cause a clean version rejection.
- **Metadata is optional and separate:** if implemented, it is an
  optional extension (and may map to an optional host interface such as
  `IModemMetadata`). It uses a standard type system, namespaced key
  registry, bounded responses and unknown-key skipping. Metadata is
  informational/descriptive and never gates packet delivery or contract
  guarantees.
- **Management/configuration is separate:** settable parameters use a
  bounded, atomic management request with validation, readback and
  profile-defined persistence. Configuration and bootloader entry over
  non-local transports require authorization.
- **Negotiated limits and flow control:** the baseline must be small
  enough for constrained MCUs, but frame size, datagram size, queue
  limits and optional windowed/credit flow control are negotiated or
  profile-specified rather than hard-coded into the core. Stop-and-wait
  reliability is the baseline; a windowed mode is optional for
  higher-rate or high-latency transports.
- **Versioning and registries:** stable registries cover message types,
  protocol features/extensions, metadata keys and mode/format IDs, with
  explicit version negotiation and reserved ranges for private/profile
  use.
- **Conformance and governance:** a normative specification with
  MUST/SHOULD/MAY language, golden vectors, negative/fuzz tests,
  conformance tests and at least two independent implementations is
  required before freezing a standard version. Coordinate optional
  interfaces with Packet.ModemHost maintainers. Until then the protocol
  stays experimental.

### 3. Open decisions before standardization

- Framing and error detection: the prototype uses COBS + CRC-16/X.25; compare with
  CRC-32 and alternative framing using measured false-accept probability
  and overhead.
- Size negotiation, queue limits and whether windowed/credit flow
  control becomes part of the baseline or an optional extension.
  Decide how to distinguish destination-table exhaustion from
  temporary transmit queue pressure.
- Normative `ERROR` responses for malformed, unsupported, busy and
  unauthorized requests (the firmware currently emits no `ERROR`).
- Exact wire exchange for host-initiated reset, transport loss and lease
  expiry, and host-adapter obligations for synthesising `LinkClosed`
  outcomes. Prevent delayed frames from a previous session matching a
  reused sequence number. Consider an explicit session identifier and
  define idempotent handshake retries.
- Extension encoding, feature/extension registry allocation,
  metadata/config permission model and authentication mechanism for
  non-local transports.

## Part II: current prototype encoding

The NinoTNC reference firmware and Python tools implement this serial
encoding with separate contract capability and protocol feature masks, negotiated metadata/config/profile
extensions, opaque payload/protocol-byte transport (the NinoTNC stock-mode
profile adds a wrapper for non-zero protocols), and host-adapter lifetime
reconciliation. Known limitations of the current prototypes (fixed frame/datagram
limits, COBS+CRC-16 framing, stop-and-wait reliability, no `ERROR`
emission, volatile config and no auth) and profile-specific details
(bootloader escape, mode numbering, metadata/config keys) are recorded in
the profile document of each implementation; see
<https://github.com/M0LTE/ninotnc-mhi/blob/main/docs/ninotnc-profile.md>
for the NinoTNC reference profile.

### 4. Serial framing and bootloader escape

- A native frame is `0x00`, COBS-encoded payload, `0x00`. COBS output
  contains no zero bytes. Receivers tolerate repeated `0x00` delimiters
  between frames: a zero starts a frame, and the next zero after a
  non-empty COBS payload ends it. Empty delimiter runs are not decoded.
- Decoded payload: 9-byte header, `len` payload bytes, 2-byte CRC.
  CRC is CRC-16/X.25 (reflected 0x8408, init 0xffff, final complement)
  over header and payload, appended low byte first; residue over the
  whole decoded frame including CRC is 0xf0b8.
- Maximum decoded frame is 640 bytes; worst-case COBS encoding plus two
  delimiters is 645 bytes; firmware encoded buffers hold 648 bytes.
  Hosts must offer at least 600 decoded bytes in `HELLO`. Shorter than
  11 decoded bytes, COBS/CRC failure or longer than 640 bytes is
  discarded.
- **Profile extension example:** the NinoTNC profile scans raw non-zero
  bytes for the stock bootloader sequence `c0 0d 37 c0` while idle
  outside a native frame and jumps to the stock bootloader. Such escapes
  are not part of the core protocol; see the device profile.

### 5. Message header

| Offset | Size | Field |
|---|---|---|
| 0 | 1 | `version` = 1 |
| 1 | 1 | `type` |
| 2 | 2 | `seq` (sender reliable sequence; 0 unsequenced) |
| 4 | 2 | `ack` (acknowledged sequence in `MSG_ACK`; 0 otherwise) |
| 6 | 1 | `flags` (reserved, 0) |
| 7 | 2 | `len` payload length |
| 9 | `len` | payload |
| 9 + `len` | 2 | CRC-16/X.25 over bytes 0..8+`len` |

The prototype accepts frames with `version = 1`. The range in `HELLO` must include that value.

### 6. Session, reliability and flow control

- `HELLO`/`HELLO_ACK` start a session and negotiate contract
  capabilities separately from protocol feature bits. A valid `HELLO` at
  any time starts a new session: both sequence directions reset to 1,
  queues/address table are dropped, RX slots/event ring/occupancy clear,
  any transmission in progress aborts, and `HELLO_ACK` is sent. Identity
  and TX timing config survive sessions until reboot. A new `HELLO` is a
  clean reconnect at the modem; the host adapter must account for any
  old-session accepted datagrams with `Dropped(LinkClosed)` and `Closed`
  before starting it (the Python `HostSession` does this automatically).
  Lease expiry clears modem state as transport loss; the host adapter
  emits `Dropped(LinkClosed)`/`Closed` for its pending work.
- Reliable messages each direction use stop-and-wait with 16-bit
  sequences starting at 1, wrapping 65535 to 1, skipping 0. Receivers
  keep `expected_seq` and `last_acked_seq`: expected is accepted,
  delivered/answered, advanced and ACKed; duplicate of last_acked is
  re-ACKed without delivery; any other sequence is ignored. The NinoTNC
  sends the transport ACK before processing the request. An ACK confirms
  receipt of the sequence. A response such as SEND_RESPONSE reports the
  operation's result.
- Sender retains the last reliable frame until matching `MSG_ACK`; retry
  the identical frame after the acknowledgement timeout advertised by
  the modem (400 ms on NinoTNC); only one reliable frame in flight.
  `MSG_ACK` is not acknowledged.
- Modem sends at most one reliable message at a time; responses/events
  queue in a 4096-byte FIFO ring. It reserves 66 bytes for each accepted
  datagram's outcome and defers a new reliable host request (no ACK) if
  free ring space is under 600 bytes above the reserve or TX ACK room is
  missing. Non-outcome events use the reserve check.
- Heartbeat: host sends `PING` when idle at least every 1000 ms; modem
  replies `PONG`. NinoTNC refreshes its 5000 ms lease for HELLO,
  four-byte PING, ACK and traffic on the active reliable request path.
  It checks expiry before processing input and starting another burst.
  Expiry clears queued work and aborts transmission without sending
  events. A new HELLO is required. Host adapters also need a bounded
  deadline for missing modem traffic, including when local writes
  continue to succeed. Heartbeats may run during a pending reliable
  request.
- `CLOSE`: reliable request, empty payload. After transport ACK, queued
  datagrams drop with `DROPPED(LinkClosed)`, an active burst finishes
  and emits `TRANSMITTED`, then `CLOSED` is queued; when `CLOSED` is
  ACKed the session deactivates. Requests other than `CLOSE` are not
  acknowledged while closing; duplicate or fresh `CLOSE` is accepted
  harmlessly.
- Malformed frames failing COBS/CRC/length/version are discarded. A
  reliable request with well-formed header but malformed payload is
  ACKed and either returns `Invalid`/`Unsupported` where defined or is
  silently dropped; the reference firmware emits no `ERROR` response.

### 7. Message types and payloads

Unsequenced (`seq = 0`): `HELLO` 0x01, `HELLO_ACK` 0x02, `ACK` 0x03,
`PING` 0x04, `PONG` 0x05, `ERROR` 0x06. All other defined types are
reliable.

#### 0x01 HELLO (host)

```
u8  proto_min = 1
u8  proto_max = 1
u16 host_max_frame        (>= 600)
u32 host_features         (feature bits the host supports)
u8  client_name_len       (0..31)
u8  client_name[...]
```

Length must equal `9 + client_name_len`; `proto_min <= 1` and
`proto_max >= 1`. Protocol features returned by the modem are
`host_features & supported_features`. Invalid `HELLO` is ignored with no
session change but refreshes the lease as a valid-CRC frame.

#### 0x02 HELLO_ACK (modem)

```
u8  selected_version = 1
u16 modem_max_frame
u16 max_datagram
u32 clock_hz
u32 capabilities
u32 protocol_features
u16 lease_ms
u32 ack_timeout_ms
u8  modem_name_len
u8  modem_name[...]
u8  fw_version_len
u8  fw_version[...]
```

The advertised frame limit applies to requests to the modem and
`max_datagram` is its upper bound. Adaptive profiles can have smaller
limits for specific destinations or paths. NinoTNC checks the host's
600-byte minimum offer, advertises its own 640-byte limit, and does not
retain the offered receive size as a negotiated transmit limit.

Contract capability assignments:

| Bit | Name |
|---:|---|
| 0 | Adaptive |
| 1 | ExactTransmitted |
| 2 | Cancel |
| 3 | ChannelBusy |
| 4 | ReceivingBracket |
| 5 | ReplyWait |
| 6 | PathReport |
| 7 | BurstNotDecoded |
| 8 | Congestion |
| 9 | Occupancy |
| 10 | ExpeditedFirstSlot |
| 11 | SenderAddress |
| 12 | Quality |

Peers keep ReceivingBracket, PathReport and BurstNotDecoded clear
while this encoding defines no events for them. Queue priority alone does not
qualify for ExpeditedFirstSlot. Lifetime, metadata and config are
handled separately from contract capability bits. See the device
profile for image-specific masks and corresponding behavior.

Protocol feature bits (`protocol_features`, separate word; the NinoTNC
reference profile supports `0x07`):

| Bit | Name | Meaning |
|---:|---|---|
| 0 | Metadata | `META_GET`/`META_LIST` extension available |
| 1 | Management/config | `SET_CONFIG`/`CONFIG_RESPONSE` extension available |
| 2 | Profile extensions | NinoTNC profile messages such as `ENTER_BOOTLOADER` available |
| 3..31 | Reserved | 0 |

Requests for an extension whose negotiated bit is clear are ignored by
the firmware.

#### 0x03 ACK, 0x04 PING, 0x05 PONG, 0x06 ERROR

ACK: `seq = 0`, `ack = acknowledged sequence`, empty payload.
PING payload: `u32 token`. PONG: `u32 token`, `u64 modem_tick` (Timer3
clock at response), sent only during an active session for 4-byte PING.
ERROR (optional, host parser accepts, the reference firmware does not emit):
`u16 code`, `u8 text_len`, `text[...]`; codes 1 bad version, 2 bad
request, 3 unsupported.

### 8. Link address encoding

- `0xff`: `LinkAddress.Everyone`.
- `0xfe`: key-only, followed by `u32 key`.
- `0x01..0x20`: full address, followed by that many opaque bytes.

Empty addresses are invalid in `SEND`; `from` must be non-empty and not
`Everyone` and is otherwise unused by the plain profile. Addresses are
compared by contract CRC-32 key (polynomial 0x04C11DB7, init 0xffffffff,
MSB-first per byte, no reflection/final invert). Key-only and full forms
of one key share address table entry and queue; events carry the form
stored when first accepted. The numeric key is little-endian on this
wire, independently of the mode's on-air representation. For example,
the key-only encoding for key `0x12345678` is `fe 78 56 34 12`,
full bytes `41 42` are encoded as `02 41 42`, and Everyone is `ff`.
Station matching by key is distinct from `LinkAddress` value equality.

### 9. Metadata request/response

`META_GET` (0x10 reliable request): `u16 count`, then `count` key IDs
(`u16`); length `2 + 2*count`; count 0 requests all supported keys.
`META_LIST` (0x11 reliable response): `u16 corr_seq`, `u16 item_count`,
items of `u16 key`, `u8 type`, `u16 len`, `value`. Unknown keys omitted.
Types: `1 u8, 2 u16, 3 u32, 4 u64, 5 i32, 6 ASCII/UTF-8 string, 7 bytes`.
Encoded payload capped at 560 bytes; items appended until full. Concrete
profile keys and per-image counts live in the device profile; this
extension is negotiated by protocol feature bit 0. Keys are still
profile-specific IDs pending a finalized standard registry.

### 10. Requests and responses

**0x20 SET_IDENTITY / 0x21 IDENTITY_RESPONSE:** request `u8 len` (1..16)
plus ASCII `A-Z 0-9 / -`; response `u16 corr_seq`, `u8 result` (0
Accepted, 1 Invalid, 2 Different). Persists across sessions until reboot.

**0x22 SEND / 0x23 SEND_RESPONSE:**

```
u32 tag
u8  flags        bit0 expedited, bit1 report_wanted (ignored)
u8  protocol     carried unchanged through host layer and mode profile
address to
address from
u16 datagram_len
u8  datagram[datagram_len]
```

Response: `u16 corr_seq`, `u8 result` (0 Accepted, 1 TooLarge, 2
QueueFull, 3 NoIdentity). Checks in order: identity set, nonzero length up to the advertised
maximum and current destination room, then queue/address room. Refused send queues nothing and raises no
`TRANSMITTED`/`DROPPED`; QueueFull may raise `CONGESTION(writable=0)` for
a known address or `Everyone`; TooLarge/NoIdentity/unknown-address
refusals raise no event. Malformed SEND payloads are dropped after ACK.
Datagrams are opaque bytes and `protocol` is carried unchanged end to
end. In the NinoTNC stock-compatible profile, protocol 0 (`Ax25Frame`)
is the stock AX.25-shaped payload; non-zero protocols use a profile
`0xFF, protocol, datagram` wrapper described in its device profile. A
future mode must carry protocol natively; the wrapper is a profile
compatibility measure, not a core requirement.

**0x24 CANCEL_TAG (u32 tag) / 0x25 CANCEL_RESPONSE (corr_seq, u16 count):**
cancels matching queued datagrams FIFO with `DROPPED(Cancelled)`; active
burst unaffected. **0x26 CANCEL_ADDRESS / 0x25:** address encoding exact
length; matches stored key/Everyone, unknown returns 0.

**0x28 SNAPSHOT / 0x29 SNAPSHOT_RESPONSE:** empty request (non-empty
ignored); response `corr_seq`, `u8 count`, then link state entries in
first-sent order.

**0x2a CLOSE:** empty payload, semantics in section 6.

**0x2b ENTER_BOOTLOADER:** profile extension example (empty payload,
requires negotiated protocol feature bit 2); semantics in the NinoTNC
profile. Not part of the core standard.

**0x2c SET_CONFIG / 0x2d CONFIG_RESPONSE:** optional management
extension. Request:

```
u16 item_count
repeat item_count:
  u16 key
  u16 len
  u8  value[len]
```

Requires negotiated protocol feature bit 1. Atomic validation before
apply. Response `corr_seq`, `u8 result` (0 Accepted, 1 Invalid
malformed/range, 2 Unsupported unknown/inapplicable). Duplicate keys use
last value. Profile keys, ranges, defaults, persistence and limits live in the
device profile.

### 11. Link state entry encoding

```
address
u8  flags: bit0 located, bit1 has_format, bit2 has_rate,
           bit3 has_recommended_rate, bit4 gone, bit5 has_reply_waits,
           bit6 has_path_state
if has_format: u16 format
if has_rate: u32 rate_bps (rounded)
if has_recommended_rate: u32 recommended_rate_bps
u8  knowledge (0 FirstContact, 1 OwnEstimate, 2 Report, 3 Configured)
u32 age_ms
u16 datagram_room
u16 burst_room
if has_reply_waits: u32 typical_ms, u32 upper_ms
if has_path_state: u8 path_state (0 Up, 1 BeingQueried, 2 Gone)
```

Plain profile: located=1, has_format=1, has_rate=1,
has_recommended_rate=0, gone=0, has_reply_waits=0, has_path_state=0,
knowledge=3 Configured, age_ms=0, datagram_room=burst_room.

### 12. Events

All are reliable modem-to-host messages with their own sequence.

**0x80 TRANSMITTED:** `u32 tag`, address `to`, `u32 burst`, `u16 format`
(0xffff none), `u32 rate_bps` (0 none), `u64 time_ticks` (clock at last
audio sample), `u64 airtime_ticks` (audio start to end, excluding key-up
lead and PTT tail). The NinoTNC emits no reply-wait fields and leaves ReplyWait clear.
Existing Python and C# readers also recognize a trailing pair of u32
millisecond values (typical, upper). Whether this form is interoperable
and how it would be advertised remain open.

**0x81 DROPPED:** `u32 tag`, `u8 reason` (0 Cancelled, 1 Expired,
2 NoLongerFits, 3 LinkClosed). The reference firmware emits 0, 2 (HDLC/IL2P/preamble packing
failure at kickoff) and 3; reason 1 is defined but not emitted.

**0x82 RECEIVED:**

```
u8  flags          bit0 has_from, bit1 has_for, bit2 has_quality
u8  protocol
u8  addressing     0 ToThisStation, 1 ToEveryone, 2 ForAddressNotYetLocated,
                   3 Unknown
if has_from: address
if has_for: address
if has_quality: i16 quality (0.01 dB units)
u16 datagram_len
u8  datagram[...]
```

Plain profile: flags=0, addressing=3 Unknown, no from/for/quality
fields; `protocol` is the carried protocol byte (0 for stock AX.25-shaped
payloads, the host's protocol value for wrapped non-zero payloads);
datagram is the opaque payload bytes without the profile wrapper.

**0x83 LINK_STATE:** one link state entry; raised once when a
non-`Everyone` destination is first accepted by a plain modem. Adaptive
modems also publish changes in the measured or learned path. OFDM
RECEIVED events carry a key-only From and may carry a key-only For and
a quality figure, as advertised by the device profile.

**0x84 CHANNEL_BUSY:** `u8 busy` (0/1) on busy state changes: own keyed
transmission or receiver DCD. The transmitter is keyed for key-up, audio
and `tx_tail_ms`; `CHANNEL_BUSY` stays true for the longer of that PTT
tail and a fixed 100 ms own-busy tail after `TRANSMITTED`.

**0x85 CONGESTION:** address, `u8 writable` (0/1). Accepting the fourth
queued datagram raises writable=0 for its destination; a refused send
while full marks a known destination (or Everyone); when a slot frees,
writable=1 is queued for each marked destination. NinoTNC keeps each
mark until it can queue the writable notification. QueueFull can also
mean the session's destination table is exhausted. A new destination
in that case receives no writable notification, even as the queue
drains.

**0x86 OCCUPANCY:**

```
u64 time_ticks
for LastMinute and LastTenMinutes:
  u32 busy_ppm, own_ppm, others_read_ppm, unreadable_ppm (0..1000000)
```

Queued every 10 s while session open. `own` counts keyed TX and own
tail; `unreadable` counts receiver busy/unreadable time as defined by the
mode profile; `others_read` is 0 (no decoded-burst sharing).

**0x87 CLOSED:** empty payload, raised once after LinkClosed drops (and
any active burst outcome), and no reliable event follows in that
session. PING can still receive PONG while close drains. A receiver
re-acknowledges a duplicate CLOSED without raising Closed again.

### 13. Queue, congestion and reset behaviour

Four queued datagram slots are shared by all destinations plus active
burst; bounded by count. Accepted datagrams end in exactly one
`TRANSMITTED` or `DROPPED` at the host contract boundary: in-session
outcomes/cancel/close come from the modem, while new `HELLO` and lease
expiry are clean modem reconnects and the host adapter emits
`DROPPED(LinkClosed)` for outstanding accepted work and `CLOSED` before
starting the new session, on disconnect or when entering the NinoTNC
bootloader. The Python host library implements this reconciliation; the
exact wire reset exchange remains a standard-track item (Part I).
Tags may repeat. Correlate admission by SEND request sequence and
account for one outcome per accepted send. An adapter mapping wider
host tags needs a reversible mapping for live work and must preserve
same-tag cancellation. A timed-out SEND can have been admitted even
when its response is unknown. A synthesized LinkClosed indicates
that the adapter lost the ability to confirm the outcome, including
when transmission may already have taken place.

CANCEL and graceful CLOSE remove waiting work in arrival order.
Expedited priority applies to selection for transmission. The event
ring reserves terminal outcomes. Some other events can be delayed
or omitted before queueing, including received datagrams under pressure.
Reliable delivery begins once an event is enqueued.
Up to 8 non-`Everyone` destinations are remembered in first-sent order;
further new addresses get QueueFull. `CLOSE` lets an active burst finish
and emit `TRANSMITTED` before `CLOSED`. `TRANSMITTED` is raised at the
last audio sample before PTT tail ends.

### 14. Implementation status and conformance

- The [NinoTNC device profile](https://github.com/M0LTE/ninotnc-mhi/blob/main/docs/ninotnc-profile.md)
  records the fixed-mode and adaptive OFDM image families, per-image
  limits, mode framing, configuration, and the Python host behavior.
  Its [validation log](https://github.com/M0LTE/ninotnc-mhi/blob/main/docs/validation.md#pr-2-to-5-integration-hardware-validation-2026-12-21)
  records the 256GP direct-cable OFDM run, duplicate tags, lease reconnect,
  and full-size mode-0 datagrams, with separate hardware coverage for
  each target.
### 15. Starter conformance vectors

Complete frames in hexadecimal, including both delimiters:

| Message | Parameters | Frame |
|---|---|---|
| PING | Token `0x12345678` | `00 03 01 04 01 01 01 01 02 04 07 78 56 34 12 6a d7 00` |
| ACK | Acknowledges `65535` | `00 03 01 03 01 03 ff ff 01 01 03 42 46 00` |
| CLOSE | Reliable sequence `1` | `00 04 01 2a 01 01 01 01 01 01 03 ec f3 00` |

A reliable sender advances from `65535` to `1`. Retransmitting the
same CLOSE or receiving a retransmitted CLOSED keeps the same
sequence. The receiver sends the corresponding ACK on each receipt
and processes the operation or event once. A complete
`M0LTE-1` address is `07 4d 30 4c 54 45 2d 31` and the matching MHI
key-only address is `fe 10 71 ec 6e`.

- Before freezing the protocol, share byte-exact vectors across hosts
  and firmware. Cover invalid input, request ACK versus admission,
  repeated tags, sequence wrap, reconnect, close retries, silent peer
  loss, queue pressure and both fixed and adaptive receive fields.
- Final framing and error detection, size and flow control, ERROR
  semantics, extension registries and authentication remain open.
