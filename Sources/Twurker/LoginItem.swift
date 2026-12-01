import Foundation
import ServiceManagement

/// "Start at Login" via the macOS 13+ login item API (shows up in
/// System Settings > General > Login Items).
enum LoginItem {
    static var isEnabled: Bool { SMAppService.mainApp.status == .enabled }

    static func set(enabled: Bool) {
        do {
            if enabled {
                if SMAppService.mainApp.status != .enabled { try SMAppService.mainApp.register() }
            } else if SMAppService.mainApp.status == .enabled {
                try SMAppService.mainApp.unregister()
            }
        } catch {
            NSLog("Twurker: login item change failed: %@", error.localizedDescription)
        }
    }
}
