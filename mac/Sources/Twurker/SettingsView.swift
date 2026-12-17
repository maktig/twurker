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
                    Text(L.t("settings.streamers.empty")).foregroundStyle(.secondary)
                }
                if model.channels.count <= Self.maxVisibleRows {
                    ForEach(model.channels, id: \.self) { streamerRow($0) }
                } else {
                    scrollingStreamers
                }
                HStack {
                    // Prompt with a hidden label: a visible label gets truncated at this width.
                    TextField(L.t("settings.streamers.addHint"), text: $newChannel,
                              prompt: Text(L.t("settings.streamers.addHint")))
                        .labelsHidden()
                        .onSubmit(add)
                    Button(L.t("settings.streamers.add"), action: add)
                        .disabled(newChannel.trimmingCharacters(in: .whitespaces).isEmpty)
                }
                if let addError {
                    Text(addError).font(.caption).foregroundStyle(.red)
                }
            } header: {
                Text(L.t("settings.streamers.header"))
            }

            Section {
                HStack {
                    if account.isSignedIn {
                        Label(L.t("settings.account.signedIn", ["username": account.username ?? L.t("settings.account.signedInFallback")]), systemImage: "checkmark.circle.fill")
                            .foregroundStyle(.green)
                        Spacer()
                        Button(L.t("settings.account.signOut")) { account.signOut() }
                    } else {
                        Text(L.t("settings.account.signedOut"))
                            .foregroundStyle(.secondary)
                        Spacer()
                        Button(L.t("settings.account.signIn")) { account.showSignIn() }
                    }
                }
            } header: {
                Text(L.t("settings.account.header"))
            } footer: {
                FooterNote(L.t("settings.account.note"))
            }

            Section {
                Picker(L.t("settings.general.frequency"), selection: $model.frequency) {
                    ForEach(PollFrequency.allCases) { f in
                        Text(f.title).tag(f)
                    }
                }
                Toggle(isOn: $model.startAtLogin) {
                    InfoLabel("settings.general.startAtLogin")
                }
                Toggle(isOn: $model.activateOnLaunch) {
                    InfoLabel("settings.general.activateOnLaunch")
                }
                Toggle(isOn: $model.startMinimized) {
                    InfoLabel("settings.general.startMinimized")
                }
                Toggle(isOn: $model.notifyLive) {
                    InfoLabel("settings.general.notifyLive")
                }
            } header: {
                Text(L.t("settings.general.header"))
            }

            Section {
                Picker(selection: $model.quality) {
                    ForEach(StreamQuality.allCases) { q in
                        Text(q.title).tag(q)
                    }
                } label: {
                    InfoLabel("settings.playback.quality")
                }
                Toggle(isOn: $model.autoWhenViewed) {
                    InfoLabel("settings.playback.autoWhenViewed")
                }
                .disabled(model.quality == .auto)
                Toggle(isOn: $model.muteNewStreams) {
                    InfoLabel("settings.playback.muteNew")
                }
            } header: {
                Text(L.t("settings.playback.header"))
            } footer: {
                FooterNote(L.t("settings.playback.note"))
            }
        }
        .formStyle(.grouped)
        .frame(width: Self.width)
    }

    static let width: CGFloat = 480

    /// Longer lists scroll instead of making the window taller.
    private static let maxVisibleRows = 6  // same as Windows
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
                // Show a streamer that was just added (the list is sorted, so it can land anywhere).
                if new.count > old.count, let added = new.first(where: { !old.contains($0) }) {
                    proxy.scrollTo(added, anchor: .center)
                }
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
            .help(L.t("settings.streamers.remove", ["channel": channel]))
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
            Toggle(L.t("streamer.autoOpen"), isOn: binding(\.autoOpen))
            Picker(L.t("streamer.sound"), selection: binding(\.mute)) {
                ForEach(ChannelMute.allCases) { Text($0.title).tag($0) }
            }
            Picker(L.t("streamer.quality"), selection: binding(\.quality)) {
                Text(L.t("streamer.qualityDefault", ["quality": model.quality.title])).tag(StreamQuality?.none)
                ForEach(StreamQuality.allCases) { Text($0.title).tag(StreamQuality?.some($0)) }
            }
            Divider()
            Text(L.t("streamer.watchedThisWeek", ["time": WatchLog.format(model.watchTimeThisWeek(channel))]))
        } label: {
            Image(systemName: "slider.horizontal.3")
                .foregroundStyle(prefs.isDefault ? Color.secondary : Color.accentColor)
        }
        .menuStyle(.borderlessButton)
        .menuIndicator(.hidden)
        .fixedSize()
        .help(L.t(prefs.isDefault ? "settings.streamers.settingsFor" : "settings.streamers.settingsForCustomized", ["channel": channel]))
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

/// A setting's name with an info icon that explains it on hover: the labels `key` and `key.info`.
private struct InfoLabel: View {
    let title: String
    let info: String

    init(_ key: String) {
        title = L.t(key)
        info = L.t(key + ".info")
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

/// A section footer: "Note:" in front, wrapped, and lined up with the section's heading.
private struct FooterNote: View {
    let text: String
    init(_ text: String) { self.text = text }

    var body: some View {
        (Text(L.t("settings.notePrefix") + " ").bold() + Text(text))
            .font(.caption).foregroundStyle(.secondary)
            .lineLimit(nil)
            .multilineTextAlignment(.leading)
            .fixedSize(horizontal: false, vertical: true)  // wrap, never truncate
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.leading, 10)  // the inset of the section headings
    }
}
