import Foundation

enum TrayIPC {
    static let uiCommandNotification = Notification.Name("com.snapfind.macos.uiCommand")
    static let settingsChangedNotification = Notification.Name("com.snapfind.macos.settingsChanged")
}
