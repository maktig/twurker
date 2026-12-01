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
                ForEach(model.channels, id: \.self) { channel in
                    HStack {
                        Image(systemName: model.status(of: channel).hasPrefix("online") ? "dot.radiowaves.left.and.right" : "person.crop.circle")
                            .foregroundStyle(model.status(of: channel).hasPrefix("online") ? .green : .secondary)
                        Text(channel)
                        Spacer()
                        Text(model.status(of: channel)).foregroundStyle(.secondary).font(.caption)
                        Button {
                            model.removeChannel(channel)
                        } label: {
                            Image(systemName: "minus.circle.fill").foregroundStyle(.red)
                        }
                        .buttonStyle(.borderless)
                        .help("Remove \(channel)")
                    }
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
            } header: {
                Text("General")
            } footer: {
                Text("While a stream is live, it's re-checked every few minutes so the window closes soon after the stream ends.")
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
