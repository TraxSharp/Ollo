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
