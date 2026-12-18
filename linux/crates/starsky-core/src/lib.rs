//! Platform-neutral logic of the Linux desktop shell (no GTK).
//! Mirrors the Windows `BackendService`, `PortFinder` and `ApplicationPaths`.

pub mod backend;
pub mod paths;
pub mod port;
