use crate::settings::{SavedWindowState, SettingsService};

/// Persists the route and geometry of each open window by index, through the settings file.
pub struct RoutePersistence<'a> {
    settings: &'a mut SettingsService,
}

impl<'a> RoutePersistence<'a> {
    pub fn new(settings: &'a mut SettingsService) -> Self {
        Self { settings }
    }

    pub fn routes(&self) -> &[SavedWindowState] {
        &self.settings.current.windows
    }

    /// Grows the list when `index` is new; without `geometry` the previous geometry is kept.
    pub fn save_route(&mut self, index: usize, route: &str, geometry: Option<&SavedWindowState>) -> Result<(), String> {
        let windows = &mut self.settings.current.windows;
        while windows.len() <= index {
            windows.push(SavedWindowState::default());
        }
        match geometry {
            Some(g) => windows[index] = SavedWindowState { route: route.into(), ..g.clone() },
            None => windows[index].route = route.into(),
        }
        self.settings.save()
    }

    pub fn remove_route(&mut self, index: usize) -> Result<(), String> {
        if index < self.settings.current.windows.len() {
            self.settings.current.windows.remove(index);
        }
        self.settings.save()
    }

    pub fn clear_all(&mut self) -> Result<(), String> {
        self.settings.current.windows.clear();
        self.settings.save()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn settings(name: &str) -> SettingsService {
        let dir = std::env::temp_dir().join(format!("starsky-route-{}-{name}", std::process::id()));
        SettingsService::load(&dir.join("settings.json"))
    }

    #[test]
    fn save_grows_list_and_keeps_geometry_without_one() {
        let mut s = settings("grow");
        let mut r = RoutePersistence::new(&mut s);
        r.save_route(2, "/c", None).unwrap();
        assert_eq!(r.routes().len(), 3);
        assert_eq!(r.routes()[2].route, "/c");
        assert_eq!(r.routes()[2].width, 1200.0);
        assert_eq!(r.routes()[0].route, "?f=/");
    }

    #[test]
    fn save_with_geometry_replaces_it() {
        let mut s = settings("geometry");
        let mut r = RoutePersistence::new(&mut s);
        let g = SavedWindowState { width: 640.0, is_maximized: true, ..Default::default() };
        r.save_route(0, "/a", Some(&g)).unwrap();
        assert_eq!(r.routes()[0], SavedWindowState { route: "/a".into(), ..g });
    }

    #[test]
    fn remove_ignores_unknown_index_and_clear_empties() {
        let mut s = settings("remove");
        let mut r = RoutePersistence::new(&mut s);
        r.save_route(1, "/b", None).unwrap();
        r.remove_route(9).unwrap();
        assert_eq!(r.routes().len(), 2);
        r.remove_route(0).unwrap();
        assert_eq!(r.routes()[0].route, "/b");
        r.clear_all().unwrap();
        assert!(r.routes().is_empty());
    }
}
