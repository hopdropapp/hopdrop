//! Sends core logs to the system log (Console.app, `log stream`) on Apple
//! platforms. `HOPDROP_LOG` overrides the filter, using `RUST_LOG` syntax.

use std::sync::Once;

const DEFAULT_FILTER: &str = "warn,hopdrop_core=info,iroh_mdns_address_lookup=info";

pub fn init() {
    static ONCE: Once = Once::new();
    ONCE.call_once(|| {
        use tracing_subscriber::{EnvFilter, layer::SubscriberExt, util::SubscriberInitExt};
        let filter = std::env::var("HOPDROP_LOG").unwrap_or_else(|_| DEFAULT_FILTER.into());
        let registry = tracing_subscriber::registry().with(EnvFilter::new(filter));
        #[cfg(target_vendor = "apple")]
        let registry = registry.with(tracing_oslog::OsLogger::new("com.noahzhu.Hopdrop", "core"));
        let _ = registry.try_init();
    });
}
