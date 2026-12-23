import Foundation
import SwitcherCore

@main struct Conflict {
    static func main() async throws {
        let root = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
        let home = root.appending(path: "home", directoryHint: .isDirectory)
        let data = root.appending(path: "store", directoryHint: .isDirectory)
        guard !FileManager.default.fileExists(atPath: home.path),
              !FileManager.default.fileExists(atPath: data.path) else { fatalError("Expected empty fixture") }
        try FileManager.default.createDirectory(at: home, withIntermediateDirectories: true)
        let live = home.appending(path: "auth.json")
        func credential(_ id: String) -> Data {
            let claims = Data(#"{"email":"fixture@example.com"}"#.utf8).base64EncodedString()
            let fields = ["account_id":id, "id_token":"x." + claims + ".x",
                          "access_token":"sample", "refresh_token":"sample"]
            return try! JSONSerialization.data(withJSONObject: ["tokens":fields], options: [.sortedKeys])
        }
        for days in 28...31 {
            let value = try WeeklyUsageNormalizer.normalize([RateLimitWindow(usedPercent: 19, windowDurationMins: days*1440, resetsAt: 2100000000)])
            precondition(value.monthDays == days && value.monthRemainingPercent == 81 && value.remainingPercent == nil && value.fiveHourRemainingPercent == nil)
        }
        let week = RateLimitWindow(usedPercent: 63, windowDurationMins: 10080, resetsAt: 2100000100)
        let month = RateLimitWindow(usedPercent: 23, windowDurationMins: 43200, resetsAt: 2100000200)
        for windows in [[week, month], [month, week]] {
            let dual = try WeeklyUsageNormalizer.normalize(windows)
            precondition(dual.remainingPercent == 37 && dual.monthRemainingPercent == 77 && dual.monthDays == 30)
            precondition(dual.resetsAt?.timeIntervalSince1970 == 2100000100 && dual.monthResetsAt?.timeIntervalSince1970 == 2100000200)
        }
        let first = credential("one"), second = credential("two")
        var ids: [UUID] = []
        for bytes in [first,second] {
            try bytes.write(to: live)
            let setup = AccountStore(baseURL: data, activeHomeURL: home, initialImportAllowed: true)
            let result = try await setup.syncActiveCredential()
            ids.append(result.activeAccountID!)
        }
        let store = AccountStore(baseURL: data, activeHomeURL: home)
        _ = try await store.loadRegistry()
        try await store.saveCurrentCredential(expected: second)
        let changed = second + Data(" ".utf8)
        try changed.write(to: live)
        do { try await store.activateTargetCredential(id: ids[0]); fatalError("overwrote renewed login") }
        catch AccountStoreError.activeCredentialMismatch {}
        guard try Data(contentsOf: live) == changed else { fatalError("changed login lost") }
        try second.write(to: live)
        try await store.saveCurrentCredential(expected: second)
        try await store.activateTargetCredential(id: ids[0])
        let external = credential("other")
        try external.write(to: live)
        do { try await store.commitActiveAccountID(ids[0]); fatalError("committed after external change") }
        catch AccountStoreError.activeCredentialMismatch {}
        do { try await store.restoreActiveCredential(id: ids[1]); fatalError("restored over new login") }
        catch AccountStoreError.activeCredentialMismatch {}
        guard try Data(contentsOf: live) == external else { fatalError("external login lost") }
        try first.write(to: live)
        try await store.restoreActiveCredential(id: ids[1])
        guard try Data(contentsOf: live) == second else { fatalError("rollback failed") }
        // One writer rotated the active credential while Desktop kept its old bytes.
        func reopened() -> AccountStore { AccountStore(baseURL: data, activeHomeURL: home) }
        let saved = await store.profileHome(id: ids[1]).appending(path: "auth.json")
        let renewed = second + Data("  ".utf8)
        try renewed.write(to: saved)
        let next = reopened()
        _ = try await next.syncActiveCredential()
        _ = try await next.syncActiveCredential()
        try await next.saveCurrentCredential(expected: renewed)
        try await next.activateTargetCredential(id: ids[0])
        try await next.restoreActiveCredential(id: ids[1])
        guard try Data(contentsOf: saved) == renewed, try Data(contentsOf: live) == second else {
            fatalError("rollback lost the independently renewed version")
        }
        let outgoing = reopened()
        _ = try await outgoing.syncActiveCredential()
        try await outgoing.saveCurrentCredential(expected: renewed)
        try await outgoing.activateTargetCredential(id: ids[0])
        try await outgoing.commitActiveAccountID(ids[0])
        let incoming = reopened()
        _ = try await incoming.syncActiveCredential()
        try await incoming.saveCurrentCredential(expected: first)
        try await incoming.activateTargetCredential(id: ids[1])
        try await incoming.commitActiveAccountID(ids[1])
        guard try Data(contentsOf: live) == renewed else { fatalError("lost renewal on round trip") }
        try changed.write(to: live)
        _ = try await reopened().syncActiveCredential()
        guard try Data(contentsOf: saved) == changed else { fatalError("lost Desktop renewal") }
        try second.write(to: live)
        try renewed.write(to: saved)
        do { _ = try await reopened().syncActiveCredential(); fatalError("silent conflict") }
        catch AccountStoreError.activeCredentialMismatch {}
        guard try Data(contentsOf: saved) == renewed, try Data(contentsOf: live) == second else {
            fatalError("changed a conflicting version")
        }
        try changed.write(to: live)
        try changed.write(to: saved)
        let owner = reopened()
        _ = try await owner.loadRegistry()
        let operation = UUID()
        let pending = try await owner.beginAddition(id: operation)
        let pendingAuth = pending.appending(path: "auth.json")
        try external.write(to: pendingAuth)
        let observer = reopened()
        _ = try await observer.loadRegistry()
        do { try await observer.recoverAdditions(); fatalError("live addition was not protected") }
        catch AccountStoreError.activeCredentialMismatch {}
        guard try Data(contentsOf: pendingAuth) == external else { fatalError("cleaned active operation") }
        try await owner.closeAddition(id: operation)
        let interrupted = UUID()
        let orphan = try await owner.beginAddition(id: interrupted)
        try FileManager.default.removeItem(at: orphan.appending(path: ".desk-owner"))
        let keep = orphan.appending(path: "keep")
        try external.write(to: keep)
        do { try await owner.closeAddition(id: interrupted); fatalError("accepted unmarked nonempty directory") }
        catch { }
        guard try Data(contentsOf: keep) == external else { fatalError("touched unmarked data") }
        try FileManager.default.removeItem(at: keep)
        try await observer.recoverAdditions()
        guard !FileManager.default.fileExists(atPath: orphan.path) else { fatalError("empty interrupted directory remains") }
        let unknown = try await owner.createProfileDirectory(id: UUID())
        let unknownAuth = unknown.appending(path: "auth.json")
        try external.write(to: unknownAuth)
        try await observer.recoverAdditions()
        guard try Data(contentsOf: unknownAuth) == external else { fatalError("removed unmarked directory") }
        print("Reopen, independent rotations, conflict, round trip, pending lease and unknown directory OK")
        print("Native conflicts OK: renewed login, change before commit, rollback conflict, normal restore")
    }
}
