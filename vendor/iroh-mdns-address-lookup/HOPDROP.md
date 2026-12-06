# iroh-mdns-address-lookup 0.6.1, patched

A copy of [iroh-mdns-address-lookup](https://github.com/n0-computer/iroh-address-lookups)
0.6.1 (MIT OR Apache-2.0) from crates.io, used through `[patch.crates-io]` in
the workspace `Cargo.toml`. The example and dev-dependencies are left out.

## The change

`MdnsAddressLookupBuilder::multicast_interfaces_v4` passes a list of local
IPv4 addresses to swarm-discovery's `with_multicast_interfaces_v4`, and
re-reads it whenever the endpoint's addresses change.

Upstream always uses the default route's interface. With a VPN or a proxy in
TUN mode that's the tunnel, so mDNS never reaches the local network and
devices side by side can't find each other. Upstream issue:
n0-computer/iroh-address-lookups#26.

## Dropping it

When upstream has an equivalent option, remove this folder, the `[patch]`
and `exclude` lines in `Cargo.toml`, and switch `core/src/node.rs` to it.
