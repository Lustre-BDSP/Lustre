# Netcode receive limits

This package is based on Netcode for GameObjects 3.2.1. The original package license and per-file hashes are included.

The local patch bounds reliable framing, allocation sizes, observer and version counts, and message lengths. It drops invalid
framing and omits rejected payloads from diagnostics. The optional receive filter lets the game check message directions and
join phases before decoding. Lustre retains its existing named messages and host approval.

When updating Netcode, compare the corresponding receive paths with the new package and retest normal paired joins, room
messages, and rejection of invalid lengths before removing the local changes.
