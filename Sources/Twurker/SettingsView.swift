import LurkerCore
import SwiftUI

// Newer SDKs also declare `@State` as a macro whose plugin ships only with full Xcode.
// The alias picks the property-wrapper struct, so Command Line Tools can build this.
private typealias ViewState<Value> = SwiftUI.State<Value>

struct SettingsView: View {
    @ObservedObject var model: AppModel
    @ObservedObject var account: TwitchAccount
    @ViewState private var newChannel = ""
    @ViewState private var addError: String?

    var body: some View {
        Form {
            Section {
                if model.channels.isEmpty {
                    Text("No streamers yet.").foregroundStyle(.secondary)
                }
                if model.channels.count <= Self.maxVisibleRows {
                    ForEach(model.channels, id: \.self) { streamerRow($0) }
                } else {
                    scrollingStreamers
                }
                HStack {
                    // Prompt with a hidden label: a visible label gets truncated at this width.
                    TextField("Add streamer (Twitch username)", text: $newChannel,
                              prompt: Text("Add streamer (Twitch username)"))
                        .labelsHidden()
                        .onSubmit(add)
                    Button("Add", action: add)
                        .disabled(newChannel.trimmingCharacters(in: .whitespaces).isEmpty)
                }
                if let addError {
                    Text(addError).font(.caption).foregroundStyle(.red)
                }
            } header: {
                Text("My favorite Twitch streamers")
            }

            Section {
                HStack {
                    if account.isSignedIn {
                        Label("Signed in as \(account.username ?? "Twitch user")", systemImage: "checkmark.circle.fill")
                            .foregroundStyle(.green)
                        Spacer()
                        Button("Sign Out") { account.signOut() }
                    } else {
                        Text("Not signed in. Streams play as a logged-out viewer.")
                            .foregroundStyle(.secondary)
                        Spacer()
                        Button("Sign In…") { account.showSignIn() }
                    }
                }
            } header: {
                Text("Twitch account")
            } footer: {
                Text("Signing in happens on twitch.tv inside this app. Your password is never stored by Twurker. The app never sends chat messages.")
                    .font(.caption).foregroundStyle(.secondary)
                    .lineLimit(nil)
                    .multilineTextAlignment(.leading)
                    .fixedSize(horizontal: false, vertical: true)  // wrap, never truncate
            }

            Section {
                Picker("Polling frequency", selection: $model.frequency) {
                    ForEach(PollFrequency.allCases) { f in
                        Text(f.title).tag(f)
                    }
                }
                Toggle(isOn: $model.startAtLogin) {
                    InfoLabel("Start at login", info: "Automatically start the app when your computer starts")
                }
                Toggle(isOn: $model.activateOnLaunch) {
                    InfoLabel("Activate on launch", info: "Automatically turns on polling when the app starts")
                }
                Toggle("Start stream windows minimized", isOn: $model.startMinimized)
                Toggle(isOn: $model.notifyLive) {
                    InfoLabel("Notify when a streamer goes live", info: "Shows a notification with a Watch button that opens the stream")
                }
            } header: {
                Text("General")
            } footer: {
                Text("While a stream is live, it's re-checked every minute so its tab closes a minute or two after the stream ends.")
                    .font(.caption).foregroundStyle(.secondary)
                    .lineLimit(nil)
                    .multilineTextAlignment(.leading)
                    .fixedSize(horizontal: false, vertical: true)  // wrap, never truncate
            }

            Section {
                Picker(selection: $model.quality) {
                    ForEach(StreamQuality.allCases) { q in
                        Text(q.title).tag(q)
                    }
                } label: {
                    InfoLabel("Stream quality", info: "The quality new stream tabs start at. Lower quality uses less bandwidth while you lurk")
                }
                Toggle(isOn: $model.autoWhenViewed) {
                    InfoLabel("Switch to Auto when I view a tab", info: "A tab stays at the quality above until you click into it, then switches to Auto")
                }
                .disabled(model.quality == .auto)
                Toggle(isOn: $model.muteNewStreams) {
                    InfoLabel("Mute new streams", info: "New stream tabs start muted. Unmute one with its speaker button")
                }
            } header: {
                Text("Playback")
            } footer: {
                Text("Each streamer can have their own auto-open, sound and quality settings: click the sliders button next to their name.")
                    .font(.caption).foregroundStyle(.secondary)
                    .lineLimit(nil)
                    .multilineTextAlignment(.leading)
                    .fixedSize(horizontal: false, vertical: true)  // wrap, never truncate
            }
        }
        .formStyle(.grouped)
        .frame(width: 480)
        .fixedSize(horizontal: false, vertical: true)
    }

    /// Longer lists scroll instead of making the window taller.
    private static let maxVisibleRows = 10
    private static let rowHeight: CGFloat = 37

    private var scrollingStreamers: some View {
        ScrollViewReader { proxy in
            ScrollView {
                VStack(spacing: 0) {
                    ForEach(model.channels, id: \.self) { channel in
                        VStack(spacing: 0) {
                            streamerRow(channel)
                                .frame(height: Self.rowHeight - 1)
                                .padding(.trailing, 14)  // keeps the scroll bar off the remove buttons
                            Divider().opacity(channel == model.channels.last ? 0 : 1)
                        }
                        .id(channel)
                    }
                }
            }
            .scrollIndicators(.visible)
            .frame(height: Self.rowHeight * CGFloat(Self.maxVisibleRows) - 1)
            .padding(.vertical, -10)  // cancel the form row's own padding
            .onChange(of: model.channels) { [old = model.channels] new in
                // Show a streamer that was just added at the end.
                if new.count > old.count, let last = new.last { proxy.scrollTo(last, anchor: .bottom) }
            }
        }
    }

    private func streamerRow(_ channel: String) -> some View {
        HStack {
            Image(systemName: model.status(of: channel).hasPrefix("online") ? "dot.radiowaves.left.and.right" : "person.crop.circle")
                .foregroundStyle(model.status(of: channel).hasPrefix("online") ? .green : .secondary)
            Text(channel)
            Spacer()
            Text(model.status(of: channel)).foregroundStyle(.secondary).font(.caption)
            channelMenu(channel)
            Button {
                model.removeChannel(channel)
            } label: {
                Image(systemName: "minus.circle.fill").foregroundStyle(.red)
            }
            .buttonStyle(.borderless)
            .help("Remove \(channel)")
        }
    }

    /// Per-streamer settings, plus this week's watch time.
    private func channelMenu(_ channel: String) -> some View {
        let prefs = model.prefs(for: channel)
        func binding<T>(_ keyPath: WritableKeyPath<ChannelPrefs, T>) -> Binding<T> {
            Binding(
                get: { model.prefs(for: channel)[keyPath: keyPath] },
                set: { value in
                    var p = model.prefs(for: channel)
                    p[keyPath: keyPath] = value
                    model.setPrefs(p, for: channel)
                }
            )
        }
        return Menu {
            Toggle("Open automatically when live", isOn: binding(\.autoOpen))
            Picker("Sound", selection: binding(\.mute)) {
                ForEach(ChannelMute.allCases) { Text($0.title).tag($0) }
            }
            Picker("Quality", selection: binding(\.quality)) {
                Text("Use default (\(model.quality.title))").tag(StreamQuality?.none)
                ForEach(StreamQuality.allCases) { Text($0.title).tag(StreamQuality?.some($0)) }
            }
            Divider()
            Text("Watched this week: \(WatchLog.format(model.watchTimeThisWeek(channel)))")
        } label: {
            Image(systemName: "slider.horizontal.3")
                .foregroundStyle(prefs.isDefault ? Color.secondary : Color.accentColor)
        }
        .menuStyle(.borderlessButton)
        .menuIndicator(.hidden)
        .fixedSize()
        .help(prefs.isDefault ? "Settings for \(channel)" : "Settings for \(channel) (customized)")
    }

    private func add() {
        let raw = newChannel
        if let error = model.addChannel(raw) {
            addError = error
        } else {
            addError = nil
            newChannel = ""
        }
    }
}

/// A setting's name with an info icon that explains it on hover.
private struct InfoLabel: View {
    let title: String
    let info: String

    init(_ title: String, info: String) {
        self.title = title
        self.info = info
    }

    var body: some View {
        HStack(spacing: 4) {
            Text(title)
            Image(systemName: "info.circle")
                .foregroundStyle(.secondary)
                .help(info)
                .accessibilityLabel(info)
        }
    }
}
