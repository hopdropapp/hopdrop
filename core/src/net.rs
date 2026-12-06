//! Network helpers: skipping a VPN, telling LAN from internet paths,
//! choosing the congestion controller, and the upload limit.

use std::{
    any::Any,
    net::{IpAddr, Ipv4Addr},
    sync::{
        Arc, Mutex,
        atomic::{AtomicU64, Ordering},
    },
    time::{Duration, Instant},
};

use iroh::endpoint::{Controller, ControllerFactory, ControllerMetrics, RttEstimator};
use noq_proto::congestion::{Bbr3Config, CubicConfig};

use crate::model::Congestion;

// ---- VPN bypass ----

/// Interfaces on the local network: up, with IPv4, and not a loopback, a
/// VPN or a proxy's TUN (those are often the default route, too).
fn lan_interfaces() -> Vec<netdev::Interface> {
    use netdev::interface::types::InterfaceType as T;
    netdev::get_interfaces()
        .into_iter()
        .filter(|i| i.is_up() && i.is_running() && !i.is_loopback() && !i.is_tun() && !i.is_point_to_point())
        .filter(|i| !matches!(i.if_type, T::Tunnel | T::ProprietaryVirtual | T::Ppp | T::Slip))
        .filter(|i| !looks_like_tunnel(&i.name))
        .filter(|i| !i.ipv4.is_empty())
        .collect()
}

/// The IPv4 address of the physical interface with the default gateway,
/// skipping tunnels, so a socket bound to it goes around a VPN.
pub fn physical_ipv4() -> Option<Ipv4Addr> {
    let mut candidates = lan_interfaces();
    // Prefer the one with a gateway, then wired over wireless, by index.
    candidates.sort_by_key(|i| (i.gateway.is_none(), !i.is_physical(), i.index));
    candidates.first().and_then(|i| i.ipv4.iter().map(|n| n.addr()).find(|a| !a.is_link_local()))
}

/// This machine's IPv4 addresses on the local network, to send multicast
/// from (mDNS, LocalSend). Left to the default route, multicast goes into a
/// VPN or TUN that has taken it, and no one nearby hears it.
pub fn lan_ipv4s() -> Vec<Ipv4Addr> {
    lan_interfaces().iter().flat_map(|i| i.ipv4.iter().map(|n| n.addr())).collect()
}

fn looks_like_tunnel(name: &str) -> bool {
    ["utun", "tun", "tap", "ipsec", "ppp", "wg", "tailscale", "zt", "gif", "stf"].iter().any(|p| name.starts_with(p))
}

// ---- LAN ----

/// Whether an address is on a local network: private, link-local or
/// unique-local, or inside one of this machine's own subnets.
pub fn is_lan(ip: IpAddr) -> bool {
    let private = match ip {
        IpAddr::V4(v4) => v4.is_private() || v4.is_link_local() || v4.is_loopback(),
        IpAddr::V6(v6) => {
            let first = v6.segments()[0];
            (first & 0xfe00) == 0xfc00 || (first & 0xffc0) == 0xfe80 || v6.is_loopback()
        }
    };
    private || on_own_subnet(ip)
}

fn on_own_subnet(ip: IpAddr) -> bool {
    netdev::get_interfaces().iter().any(|i| match ip {
        IpAddr::V4(v4) => i.ipv4.iter().any(|n| n.contains(&v4)),
        IpAddr::V6(v6) => i.ipv6.iter().any(|n| n.contains(&v6)),
    })
}

// ---- upload limit ----

/// A token bucket shared by every outgoing transfer. A rate of 0 is no limit.
pub struct RateLimiter {
    rate: AtomicU64,
    state: Mutex<(f64, Instant)>,
}

impl RateLimiter {
    pub fn new(rate: u64) -> Self {
        RateLimiter { rate: AtomicU64::new(rate), state: Mutex::new((0.0, Instant::now())) }
    }

    pub fn set_rate(&self, rate: u64) {
        self.rate.store(rate, Ordering::Relaxed);
    }

    pub fn rate(&self) -> u64 {
        self.rate.load(Ordering::Relaxed)
    }

    /// Waits until `n` bytes may go out.
    pub async fn take(&self, n: usize) {
        loop {
            let rate = self.rate() as f64;
            if rate <= 0.0 {
                return;
            }
            let wait = {
                let mut s = self.state.lock().unwrap();
                let now = Instant::now();
                // At most a quarter second of burst.
                s.0 = (s.0 + now.duration_since(s.1).as_secs_f64() * rate).min(rate / 4.0);
                s.1 = now;
                if s.0 >= n as f64 || s.0 >= rate / 4.0 {
                    s.0 -= n as f64;
                    return;
                }
                Duration::from_secs_f64((n as f64 - s.0) / rate)
            };
            tokio::time::sleep(wait.min(Duration::from_millis(250))).await;
        }
    }
}

// ---- congestion control ----

pub fn controller(
    kind: Congestion,
    upload_limit: u64,
    circuit_breaker: bool,
) -> Arc<dyn ControllerFactory + Send + Sync> {
    match kind {
        Congestion::Bbr => Arc::new(Bbr3Config::default()),
        Congestion::Cubic => Arc::new(CubicConfig::default()),
        Congestion::Brutal => Arc::new(BrutalConfig { rate: upload_limit, circuit_breaker }),
    }
}

/// How long Brutal measures the line when it has no rate to go by.
const PROBE: Duration = Duration::from_secs(3);
/// Delivery rate samples during the probe.
const SAMPLE: Duration = Duration::from_millis(200);
/// Loss is judged over this long.
const LOSS_WINDOW: Duration = Duration::from_secs(1);
/// More loss than this trips the breaker.
const LOSS_LIMIT: f64 = 0.2;
/// The breaker stays tripped this long before Brutal tries again.
const TRIPPED_FOR: Duration = Duration::from_secs(10);
const MIN_WINDOW_PACKETS: u64 = 4;

#[derive(Debug, Clone)]
pub struct BrutalConfig {
    /// Bytes per second; 0 measures the line first.
    pub rate: u64,
    pub circuit_breaker: bool,
}

impl ControllerFactory for BrutalConfig {
    fn build(self: Arc<Self>, now: Instant, current_mtu: u16) -> Box<dyn Controller> {
        let mtu = current_mtu as u64;
        Box::new(Brutal {
            config: (*self).clone(),
            mtu,
            rate: self.rate,
            rtt: Duration::from_millis(100),
            probe_until: (self.rate == 0).then_some(now + PROBE),
            probe_window: 10 * mtu,
            sample_start: now,
            sample_bytes: 0,
            best_rate: 0,
            loss_start: now,
            acked: 0,
            lost: 0,
            tripped_until: None,
            fallback_window: 10 * mtu,
        })
    }
}

/// Sends at a fixed rate whatever the loss: the window is the rate times
/// the round trip, twice over to ride out jitter. With no rate given it
/// first grows like slow start and keeps the best delivery rate it saw.
/// The circuit breaker backs off like Reno for a while when loss gets heavy,
/// so a bad link doesn't drown everyone else on it.
#[derive(Debug, Clone)]
struct Brutal {
    config: BrutalConfig,
    mtu: u64,
    rate: u64,
    rtt: Duration,
    probe_until: Option<Instant>,
    probe_window: u64,
    sample_start: Instant,
    sample_bytes: u64,
    best_rate: u64,
    loss_start: Instant,
    acked: u64,
    lost: u64,
    tripped_until: Option<Instant>,
    fallback_window: u64,
}

impl Brutal {
    fn min_window(&self) -> u64 {
        MIN_WINDOW_PACKETS * self.mtu
    }

    fn judge_loss(&mut self, now: Instant) {
        if now.duration_since(self.loss_start) < LOSS_WINDOW {
            return;
        }
        let total = self.acked + self.lost;
        if self.config.circuit_breaker && total > 0 && self.lost as f64 / total as f64 > LOSS_LIMIT {
            if self.tripped_until.is_none() {
                tracing::info!(loss = self.lost as f64 / total as f64, "brutal: too much loss, backing off");
                self.fallback_window = (self.window() / 2).max(self.min_window());
            }
            self.tripped_until = Some(now + TRIPPED_FOR);
        }
        self.loss_start = now;
        self.acked = 0;
        self.lost = 0;
    }
}

impl Controller for Brutal {
    fn on_ack(&mut self, now: Instant, _sent: Instant, bytes: u64, _pn: u64, _app_limited: bool, rtt: &RttEstimator) {
        self.rtt = rtt.get().max(Duration::from_millis(1));
        self.acked += bytes;
        if let Some(until) = self.tripped_until {
            if now >= until {
                self.tripped_until = None;
            } else {
                // Reno-style growth while tripped.
                self.fallback_window += self.mtu * bytes / self.fallback_window.max(1);
            }
        }
        if let Some(until) = self.probe_until {
            self.probe_window += bytes;
            self.sample_bytes += bytes;
            let span = now.duration_since(self.sample_start);
            if span >= SAMPLE {
                let r = (self.sample_bytes as f64 / span.as_secs_f64()) as u64;
                self.best_rate = self.best_rate.max(r);
                self.sample_start = now;
                self.sample_bytes = 0;
            }
            if now >= until {
                self.probe_until = None;
                self.rate = self.best_rate.max(self.mtu * 10);
                tracing::info!(rate = self.rate, "brutal: measured the line");
            }
        }
        self.judge_loss(now);
    }

    fn on_congestion_event(
        &mut self,
        now: Instant,
        _sent: Instant,
        _is_persistent_congestion: bool,
        _is_ecn: bool,
        lost_bytes: u64,
        _largest_lost_pn: u64,
    ) {
        self.lost += lost_bytes;
        if self.probe_until.is_some() {
            // Loss while probing means the line is full: stop growing.
            self.probe_window = (self.probe_window * 7 / 8).max(self.min_window());
        }
        if self.tripped_until.is_some() {
            self.fallback_window = (self.fallback_window / 2).max(self.min_window());
        }
        self.judge_loss(now);
    }

    fn on_mtu_update(&mut self, new_mtu: u16) {
        self.mtu = new_mtu as u64;
    }

    fn window(&self) -> u64 {
        if self.tripped_until.is_some() {
            return self.fallback_window;
        }
        if self.probe_until.is_some() {
            return self.probe_window;
        }
        let w = (self.rate as f64 * self.rtt.as_secs_f64() * 2.0) as u64;
        w.max(self.min_window())
    }

    fn metrics(&self) -> ControllerMetrics {
        let mut m = ControllerMetrics::default();
        m.congestion_window = self.window();
        m.pacing_rate = (self.rate > 0 && self.tripped_until.is_none()).then_some(self.rate * 8);
        m.bandwidth_estimate = (self.best_rate > 0).then_some(self.best_rate * 8);
        m
    }

    fn clone_box(&self) -> Box<dyn Controller> {
        Box::new(self.clone())
    }

    fn initial_window(&self) -> u64 {
        10 * self.mtu
    }

    fn into_any(self: Box<Self>) -> Box<dyn Any> {
        self
    }
}
