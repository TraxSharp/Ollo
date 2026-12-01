import Foundation
import Testing
@testable import Ollo

/// The app's sync job stops while its server is down, and comes back with it.
@MainActor @Suite struct SyncJobTests {
    @Test func stopsWhileTheServerIsDownAndComesBackWithIt() {
        let job = SyncJob()
        job.start(url: URL(string: "http://127.0.0.1:5999")!)
        job.serverDown()
        #expect(!job.isActive)
        job.serverUp()
        #expect(job.isActive)
        #expect(job.url.absoluteString == "http://127.0.0.1:5999")
        job.stop()
    }

    @Test func aJobThatWasntRunningStaysOff() {
        let job = SyncJob()
        job.serverDown()
        job.serverUp()
        #expect(!job.isActive)
        job.start()
        job.stop()
        job.serverDown()
        job.serverUp()
        #expect(!job.isActive)
    }

    @Test func aServerThatCantComeBackLeavesItOff() {
        let job = SyncJob()
        job.start()
        job.serverDown()
        job.serverFailed()
        job.serverUp()
        #expect(!job.isActive)
    }
}

/// What the sync job is told about its key, by where the keys come from: one way, never two.
@MainActor @Suite struct SyncJobKeyTests {
    let url = URL(string: "http://127.0.0.1:5410")!

    @Test func aCommandIsHandedOverAndNoKey() {
        let env = SyncJob.environment(url: url, home: "/Users/me", keyCommand: "pass show ollo/sync-key")
        #expect(env["OLLO_SYNC_KEY_COMMAND"] == "pass show ollo/sync-key")
        #expect(env["OLLO_SYNC_KEY_STDIN"] == nil)
        #expect(env["OLLO_SYNC_KEY_REF"] == nil)
        #expect(env["OLLO_URL"] == "http://127.0.0.1:5410/trax/graphql")
        #expect(env["HOME"] == "/Users/me")
    }

    @Test func otherwiseTheKeyComesOnStdin() {
        let env = SyncJob.environment(url: url, home: "/Users/me", keyCommand: nil)
        #expect(env["OLLO_SYNC_KEY_STDIN"] == "1")
        #expect(env["OLLO_SYNC_KEY_COMMAND"] == nil)
        #expect(env["OLLO_SYNC_KEY_REF"] == nil)
    }

    @Test func onlyTheCommandSourceHandsOverACommand() {
        #expect(SyncJob.keyCommand(source: .command, command: "bw get password \"Ollo sync key\"") == "bw get password \"Ollo sync key\"")
        // On this Mac with no command set yet, the keys are made fresh and the app holds them: stdin.
        #expect(SyncJob.keyCommand(source: .command, command: nil) == nil)
        #expect(SyncJob.keyCommand(source: .command, command: "  ") == nil)
        #expect(SyncJob.keyCommand(source: .keychain, command: "pass show x") == nil)
        #expect(SyncJob.keyCommand(source: .nothing, command: "pass show x") == nil)
    }

    @Test func theLaunchAgentIsUsedOnlyForACommandWithAServer() {
        #expect(SyncJob.usesAgent(mode: .remote, keyCommand: "pass show x", agentInstalled: true))
        #expect(!SyncJob.usesAgent(mode: .remote, keyCommand: "pass show x", agentInstalled: false))
        #expect(!SyncJob.usesAgent(mode: .remote, keyCommand: nil, agentInstalled: true))
        #expect(!SyncJob.usesAgent(mode: .local, keyCommand: "pass show x", agentInstalled: true))
    }

    @Test func theLaunchAgentGetsTheCommandInsteadOfA1PasswordItem() {
        let old = ["OLLO_URL": "https://ollo.example.ts.net/trax/graphql", "OLLO_SYNC_KEY_REF": "op://V/Ollo sync key/password",
                   "OLLO_SYNC_KEY_STDIN": "0", "PATH": "/usr/bin:/bin"]
        let new = SyncJob.agentEnvironment(old, keyCommand: "op read --no-newline \"op://V/Ollo sync key/password\"")
        #expect(new["OLLO_SYNC_KEY_COMMAND"] == "op read --no-newline \"op://V/Ollo sync key/password\"")
        #expect(new["OLLO_SYNC_KEY_REF"] == nil)
        #expect(new["OLLO_SYNC_KEY_STDIN"] == nil)
        #expect(new["OLLO_URL"] == old["OLLO_URL"])
        #expect(new["PATH"] == old["PATH"])
    }
}
