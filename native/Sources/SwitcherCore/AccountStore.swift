import Foundation
#if canImport(Darwin)
import Darwin
#endif
#if os(Windows)
import SwitcherPlatform
#endif

private struct CacheUnavailable: LocalizedError {
    var errorDescription: String? { "Quota cache unavailable." }
}

public protocol AccountStoring: Sendable {
    func loadRegistry() async throws -> AccountRegistry
    func profile(id: UUID) async throws -> AccountProfile
    func validateSavedProfile(_ profile: AccountProfile) async throws
    func activeCredentialExists() async -> Bool
    func clearActiveCredential() async throws
    func activeCodexHome() async -> URL
    func savedVersion(id: UUID) async throws -> Data
    func saveCurrentCredential(expected: Data) async throws
    func activateTargetCredential(id: UUID) async throws
    func restoreActiveCredential(id: UUID) async throws
    func commitActiveAccountID(_ id: UUID) async throws
}

public actor AccountStore: AccountStoring {
    public let baseURL: URL
    public let activeHomeURL: URL

    private let fileManager: FileManager
    private let legacyBaseURL: URL?
    private var registry: AccountRegistry?
    private var registryBytes: Data?
    private var holdingLock = false

    // Only a missing leaf is recoverable. Missing parents, ACL errors and links fail closed.
    private func existingBytes(_ url: URL) throws -> Data? {
        try checkPath(url)
        #if os(Windows)
        let status = switcher_file_status(url.path)
        if status == 2 { return nil } // ERROR_FILE_NOT_FOUND
        guard status == 0 else { throw windowsError(status) }
        #else
        if !fileManager.fileExists(atPath: url.path) { return nil }
        #endif
        return try readChecked(url)
    }

    private func withRegistryLock<T>(_ work: () throws -> T) throws -> T {
        if holdingLock { return try work() }
        #if os(Windows)
        guard let lock = switcher_lock(baseURL.appending(path: ".desk-registry.lock").path) else {
            throw AccountStoreError.activeCredentialMismatch
        }
        defer { switcher_unlock(lock) }
        #endif
        holdingLock = true
        defer { holdingLock = false }
        return try work()
    }

    private func verifyRegistry() throws {
        guard try existingBytes(accountsURL) == registryBytes else { throw AccountStoreError.activeCredentialMismatch }
    }
    private var initialImportAllowed: Bool
    private let importProof: String?
    private var usageCache: UsageCache?
    private var cacheVersion: Data?
    private var needsCacheRewrite = false
    private var damagedCache = false
    private var expectedLive: Data?
    private var installedLive: Data?
    private var rollbackSaved: Data?

    public init(
        baseURL: URL? = nil,
        legacyBaseURL: URL? = nil,
        activeHomeURL: URL? = nil,
        initialImportAllowed: Bool = false, importProof: String? = nil,
        fileManager: FileManager = .default
    ) {
        self.initialImportAllowed = initialImportAllowed
        self.importProof = importProof
        self.fileManager = fileManager
        #if os(Windows)
        let applicationSupportURL = URL(fileURLWithPath: ProcessInfo.processInfo.environment["LOCALAPPDATA"]
            ?? fileManager.homeDirectoryForCurrentUser.appendingPathComponent("AppData/Local").path)
        #else
        let applicationSupportURL = fileManager.urls(
            for: .applicationSupportDirectory,
            in: .userDomainMask
        )[0]
        #endif
        if let baseURL {
            self.baseURL = baseURL
            self.legacyBaseURL = legacyBaseURL
        } else {
            self.baseURL = applicationSupportURL.appending(
                path: "Codex Account Switcher",
                directoryHint: .isDirectory
            )
            self.legacyBaseURL = applicationSupportURL.appending(
                path: "Codex Account Switcher Lite",
                directoryHint: .isDirectory
            )
        }
        self.activeHomeURL = activeHomeURL
            ?? ProcessInfo.processInfo.environment["CODEX_HOME"].map { URL(fileURLWithPath: $0) }
            ?? fileManager.homeDirectoryForCurrentUser.appending(path: ".codex", directoryHint: .isDirectory)
    }

    private var accountsURL: URL { baseURL.appending(path: "accounts.json") }
    private var settingsURL: URL { baseURL.appending(path: "settings.json") }
    private var usageCacheURL: URL { baseURL.appending(path: "usage-cache-v2.json") }
    private var profilesURL: URL { baseURL.appending(path: "accounts", directoryHint: .isDirectory) }
    public nonisolated var resetExpiryLogURL: URL { baseURL.appending(path: "reset-expiry-experiment.jsonl") }

    func loadResetExpiryLog() throws -> [ResetExpiryEvent] {
        try prepareDirectories()
        guard fileManager.fileExists(atPath: resetExpiryLogURL.path) else { return [] }
        return try readChecked(resetExpiryLogURL).split(separator: 0x0A).map {
            try Self.decoder.decode(ResetExpiryEvent.self, from: Data($0))
        }
    }

    func appendResetExpiryLog(_ events: [ResetExpiryEvent]) throws {
        try prepareDirectories()
        try checkPath(resetExpiryLogURL)
        if !fileManager.fileExists(atPath: resetExpiryLogURL.path) {
            try secureAtomicWrite(Data(), to: resetExpiryLogURL)
        }
        try restrictPermissions(resetExpiryLogURL, directory: false)
        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        encoder.outputFormatting = [.sortedKeys]
        var bytes = Data()
        for event in events {
            bytes.append(try encoder.encode(event))
            bytes.append(0x0A)
        }
        let handle = try FileHandle(forWritingTo: resetExpiryLogURL)
        do {
            try handle.seekToEnd()
            try handle.write(contentsOf: bytes)
            try handle.synchronize()
        } catch {
            try? handle.close()
            throw error
        }
        try handle.close()
    }

    public func loadRegistry() throws -> AccountRegistry {
        try prepareDirectories()
        if let registry { return registry }
        guard fileManager.fileExists(atPath: accountsURL.path) else {
            registry = .empty
            return .empty
        }
        let bytes = try readChecked(accountsURL)
        var loaded = try Self.decoder.decode(AccountRegistry.self, from: bytes)
        registryBytes = bytes
        for row in loaded.accounts {
            let staged = pendingDirectory(row.id)
            if fileManager.fileExists(atPath: staged.path) {
                try withRegistryLock {
                    try verifyRegistry()
                    let proof = try readChecked(removalReceipt(row.id))
                    let bytes = try existingBytes(staged.appending(path: "auth.json"))
                    try verifyProof(String(data: proof, encoding: .utf8), id: row.id, data: bytes)
                    try moveDirectory(staged, profileHome(id: row.id))
                    try? fileManager.removeItem(at: removalReceipt(row.id))
                }
            }
        }
        if loaded.accounts.contains(where: { $0.accountID == nil }) {
            try withRegistryLock {
                try verifyRegistry()
                var checked: [(URL, Data)] = []
                for index in loaded.accounts.indices where loaded.accounts[index].accountID == nil {
                    let profile = loaded.accounts[index]
                    let url = profileHome(id: profile.id).appending(path: "auth.json")
                    let data = try readChecked(url)
                    guard let saved = try CredentialIdentity.decode(data), let email = saved.email,
                          let address = profile.email, email.caseInsensitiveCompare(address) == .orderedSame else {
                        throw AccountStoreError.activeCredentialMismatch
                    }
                    loaded.accounts[index].accountID = saved.accountID
                    checked.append((url, data))
                }
                guard let active = loaded.accounts.first(where: { $0.id == loaded.activeAccountID }),
                      let live = try CredentialIdentity.read(from: activeHomeURL), live.matches(active),
                      Set(loaded.accounts.map(\.id)).count == loaded.accounts.count else {
                    throw AccountStoreError.activeCredentialMismatch
                }
                for row in loaded.accounts {
                    let identity = AccountIdentity(accountID: row.accountID, email: row.email)
                    guard loaded.accounts.filter({ identity.matches($0) }).count == 1 else { throw AccountStoreError.duplicateAccount }
                }
                for (url, data) in checked {
                    guard try readChecked(url) == data else { throw AccountStoreError.activeCredentialMismatch }
                }
                try saveRegistry(loaded)
            }
        }
        registry = loaded
        return loaded
    }

    public func loadSettings() throws -> AppSettings {
        try prepareDirectories()
        guard fileManager.fileExists(atPath: settingsURL.path) else { return .default }
        return try Self.decoder.decode(AppSettings.self, from: readChecked(settingsURL))
    }

    public func saveSettings(_ settings: AppSettings) throws {
        try prepareDirectories()
        try writeJSON(settings, to: settingsURL)
    }

    public func loadUsageCache() throws -> UsageCache {
        try prepareDirectories()
        if let usageCache { return usageCache }
        cacheVersion = try existingBytes(usageCacheURL)
        damagedCache = false
        needsCacheRewrite = false
        guard let bytes = cacheVersion else {
            usageCache = .empty
            return .empty
        }
        guard bytes.count <= 524288 else { throw AccountStoreError.activeCredentialMismatch }
        // Keep unfamiliar schemas intact. Back up damaged data before replacing it.
        guard let object = try? JSONSerialization.jsonObject(with: bytes, options: [.fragmentsAllowed]) else {
            damagedCache = true
            usageCache = .empty
            return .empty
        }
        guard let dictionary = object as? [String: Any], Set(dictionary.keys) == ["entries"] else {
            throw AccountStoreError.activeCredentialMismatch
        }
        guard let rows = dictionary["entries"] as? [Any] else { throw CacheUnavailable() }
        var loaded = UsageCache.empty
        var seen = Set<UUID>()
        var duplicates = Set<UUID>()
        let decoder = Self.decoder
        for row in rows {
            guard let fields = row as? [String: Any] else { damagedCache = true; continue }
            // Never discard fields introduced by a newer writer during a repair.
            guard Set(fields.keys).isSubset(of: ["profileID", "usage", "fetchedAt", "pollID"]) else {
                throw CacheUnavailable()
            }
            if let usage = fields["usage"] as? [String: Any] {
                guard Set(usage.keys).isSubset(of: ["remainingPercent", "resetsAt", "monthDays", "monthRemainingPercent", "monthResetsAt", "fiveHourRemainingPercent",
                    "fiveHourResetsAt", "resetCreditsRemaining", "resetCredits"]) else { throw CacheUnavailable() }
                if let credits = usage["resetCredits"] as? [Any] {
                    for case let credit as [String: Any] in credits {
                        guard Set(credit.keys).isSubset(of: ["id", "status", "resetType", "expiresAt"]) else {
                            throw CacheUnavailable()
                        }
                    }
                }
            }
            // Even a malformed duplicate makes its sibling ambiguous.
            if let raw = fields["profileID"] as? String, let id = UUID(uuidString: raw), !seen.insert(id).inserted {
                duplicates.insert(id)
            }
            let data = try JSONSerialization.data(withJSONObject: fields)
            guard let entry = try? decoder.decode(UsageCacheEntry.self, from: data),
                  (28...31).contains(entry.usage.monthDays ?? 30),
                  entry.usage.remainingPercent != nil || entry.usage.monthRemainingPercent != nil || entry.usage.fiveHourRemainingPercent != nil,
                  (entry.usage.remainingPercent == nil) == (entry.usage.resetsAt == nil),
                  (entry.usage.fiveHourRemainingPercent == nil) == (entry.usage.fiveHourResetsAt == nil),
                  (entry.usage.monthDays == nil) == (entry.usage.monthRemainingPercent == nil),
                  (entry.usage.monthDays == nil) == (entry.usage.monthResetsAt == nil),
                  (0...100).contains(entry.usage.monthRemainingPercent ?? 0),
                  (0...100).contains(entry.usage.remainingPercent ?? 0),
                  (0...100).contains(entry.usage.fiveHourRemainingPercent ?? 0) else {
                damagedCache = true
                continue
            }
            loaded.entries.append(entry)
        }
        needsCacheRewrite = !duplicates.isEmpty
        loaded.entries.removeAll { duplicates.contains($0.profileID) }
        usageCache = loaded
        return loaded
    }

    public func cacheWeeklyUsage(_ usage: WeeklyUsage, profileID: UUID, fetchedAt: Date = Date(), pollID: UUID? = nil) throws {
        let registry = try loadRegistry()
        guard let expected = registry.accounts.first(where: { $0.id == profileID }) else { return }
        try validateSavedProfile(expected)
        var cache = try loadUsageCache()
        let entry = UsageCacheEntry(profileID: profileID, usage: usage, fetchedAt: fetchedAt, pollID: pollID)
        cache.entries.removeAll { $0.profileID == profileID }
        cache.entries.append(entry)
        try saveUsageCache(cache)
    }

    public func profile(id: UUID) throws -> AccountProfile {
        let registry = try loadRegistry()
        guard let profile = registry.accounts.first(where: { $0.id == id }) else {
            throw AccountStoreError.profileNotFound
        }
        return profile
    }

    public func profileHome(id: UUID) -> URL {
        profilesURL.appending(path: id.uuidString, directoryHint: .isDirectory)
    }

    public func readSubscriptionSnapshot(profile: AccountProfile, isActive: Bool) -> SubscriptionSnapshot? {
        func read(_ path: URL) -> SubscriptionSnapshot? {
            guard let credential = try? readChecked(path) else { return nil }
            return SubscriptionSnapshotReader.read(
                credential: credential,
                expectedAccountID: profile.accountID,
                expectedEmail: profile.email
            )
        }

        let saved = read(profileHome(id: profile.id).appending(path: "auth.json"))
        guard isActive else { return saved }
        let current = read(activeHomeURL.appending(path: "auth.json"))
        guard let current else { return saved }
        guard let saved else { return current }
        return current.lastChecked >= saved.lastChecked ? current : saved
    }

    public func activeCodexHome() -> URL { activeHomeURL }

    public func activeCredentialExists() -> Bool {
        fileManager.fileExists(atPath: activeHomeURL.appending(path: "auth.json").path)
    }

    // A pair of matching receipts distinguishes our unfinished operation from an
    // arbitrary directory in a shared store. An OS lease protects a concurrent login.
    private func pendingAdd(_ id: UUID) -> URL {
        baseURL.appending(path: ".desk-add-" + id.uuidString + ".pending")
    }

    private func ownerMark(_ id: UUID) -> URL {
        profileHome(id: id).appending(path: ".desk-owner")
    }

    #if os(Windows)
    private var addLocks: [UUID: UnsafeMutableRawPointer] = [:]
    #endif

    private func lockAddition(_ id: UUID) throws {
        #if os(Windows)
        let path = baseURL.appending(path: ".desk-add-" + id.uuidString + ".lock")
        guard addLocks[id] == nil, let handle = switcher_lock(path.path) else {
            throw AccountStoreError.activeCredentialMismatch
        }
        addLocks[id] = handle
        #endif
    }

    private func unlockAddition(_ id: UUID) {
        #if os(Windows)
        if let handle = addLocks.removeValue(forKey: id) { switcher_unlock(handle) }
        #endif
    }

    public func beginAddition(id: UUID) throws -> URL {
        try withRegistryLock {
            try verifyRegistry()
            try lockAddition(id)
            do {
                let home = try createProfileDirectory(id: id)
                let receipt = Data((id.uuidString + ":" + UUID().uuidString).utf8)
                try checkedWrite(receipt, to: ownerMark(id), replacing: nil)
                try checkedWrite(receipt, to: pendingAdd(id), replacing: nil)
                return home
            } catch {
                unlockAddition(id)
                throw error
            }
        }
    }

    private func finishAddition(_ id: UUID) throws {
        try verifyRegistry()
        let registry = try loadRegistry()
        let registered = registry.accounts.contains { $0.id == id }
        let folder = profileHome(id: id)
        let ticket = pendingAdd(id)
        guard let receipt = try existingBytes(ticket),
              let value = String(data: receipt, encoding: .utf8),
              value.hasPrefix(id.uuidString + ":"), value.count == 73,
              UUID(uuidString: String(value.suffix(36))) != nil else {
            throw AccountStoreError.activeCredentialMismatch
        }
        try checkPath(folder)
        #if os(Windows)
        let presence = switcher_file_status(folder.path)
        guard presence == 0 || presence == 2 else { throw windowsError(presence) }
        let exists = presence == 0
        #else
        let exists = fileManager.fileExists(atPath: folder.path)
        #endif
        if exists {
            let owner = try existingBytes(ownerMark(id))
            if registered {
                // Idempotent even if a previous run removed the marker before exiting.
                if owner == receipt { try fileManager.removeItem(at: ownerMark(id)) }
            } else if owner == nil {
                // Older builds or a crash can leave a ticket and an empty directory.
                // Never traverse this unmarked directory. The OS rejects a nonempty root.
                try verifyRegistry()
                guard try existingBytes(ticket) == receipt else {
                    throw AccountStoreError.activeCredentialMismatch
                }
                try removeEmptyDirectory(folder)
            } else {
                guard owner == receipt else { throw AccountStoreError.activeCredentialMismatch }
                #if os(Windows)
                // The CLI can leave deep caches and read-only files even on cancel.
                // Preflight the complete tree before touching it, keeping the receipt for retries.
                let probe = switcher_pending_children(folder.path, 0)
                guard probe == 0 else { throw windowsError(probe) }
                try verifyRegistry()
                guard try existingBytes(ownerMark(id)) == receipt, try existingBytes(ticket) == receipt else {
                    throw AccountStoreError.activeCredentialMismatch
                }
                let status = switcher_pending_children(folder.path, 1)
                guard status == 0 else { throw windowsError(status) }
                #else
                try checkRemovalTree(folder)
                try verifyRegistry()
                let auth = folder.appending(path: "auth.json")
                if try existingBytes(auth) != nil { try fileManager.removeItem(at: auth) }
                // Keep ownership evidence until the last potentially blocked child is gone.
                for child in try fileManager.contentsOfDirectory(at: folder, includingPropertiesForKeys: [.isDirectoryKey]) {
                    if child.lastPathComponent == ".desk-owner" { continue }
                    try checkPath(child)
                    if try child.resourceValues(forKeys: [.isDirectoryKey]).isDirectory == true {
                        try removeProfileDirectory(child)
                    } else {
                        try fileManager.removeItem(at: child)
                    }
                }
                #endif
                try fileManager.removeItem(at: ownerMark(id))
                try removeEmptyDirectory(folder)
            }
        }
        try fileManager.removeItem(at: ticket)
    }

    private func removeEmptyDirectory(_ folder: URL) throws {
        #if os(Windows)
        let code = switcher_remove_empty(folder.path)
        guard code == 0 else { throw windowsError(code) }
        #else
        guard try fileManager.contentsOfDirectory(atPath: folder.path).isEmpty else {
            throw AccountStoreError.activeCredentialMismatch
        }
        try fileManager.removeItem(at: folder)
        #endif
    }

    public func closeAddition(id: UUID) throws {
        defer { unlockAddition(id) }
        try withRegistryLock { try finishAddition(id) }
    }

    public func recoverAdditions() throws {
        let prefix = ".desk-add-", suffix = ".pending"
        let names = try fileManager.contentsOfDirectory(atPath: baseURL.path)
        var failed = false
        for name in names where name.hasPrefix(prefix) && name.hasSuffix(suffix) {
            guard let id = UUID(uuidString: String(name.dropFirst(prefix.count).dropLast(suffix.count))),
                  name == prefix + id.uuidString + suffix else { continue }
            do {
                try withRegistryLock {
                    try lockAddition(id)
                    defer { unlockAddition(id) }
                    try finishAddition(id)
                }
            } catch { failed = true }
        }
        if failed { throw AccountStoreError.activeCredentialMismatch }
    }

    public func createProfileDirectory(id: UUID) throws -> URL {
        try prepareDirectories()
        let directory = profileHome(id: id)
        try checkPath(directory)
        guard !fileManager.fileExists(atPath: directory.path) else { throw AccountStoreError.duplicateAccount }
        try fileManager.createDirectory(at: directory, withIntermediateDirectories: false)
        try restrictPermissions(directory, directory: true)
        return directory
    }

    public func importCurrentProfile(_ profile: AccountProfile) throws {
        let source = activeHomeURL.appending(path: "auth.json")
        guard fileManager.fileExists(atPath: source.path) else {
            throw AccountStoreError.activeCredentialMissing
        }
        try importProfile(profile, credential: readChecked(source))
    }

    private func importProfile(_ profile: AccountProfile, credential: Data) throws {
        var current = try loadRegistry()
        guard current.accounts.count < 100 else { throw AccountStoreError.duplicateAccount }
        let home = try createProfileDirectory(id: profile.id)
        do {
            try secureAtomicWrite(credential, to: home.appending(path: "auth.json"))
            try agree(profile.id, credential)
            current.accounts.append(profile)
            current.activeAccountID = profile.id
            try saveRegistry(current)
        } catch {
            try discardUnregisteredProfile(id: profile.id)
            throw error
        }
    }

    public func addProfile(_ profile: AccountProfile) throws {
        let authURL = profileHome(id: profile.id).appending(path: "auth.json")
        guard fileManager.fileExists(atPath: authURL.path) else {
            throw AccountStoreError.targetCredentialMissing
        }
        try validateSavedProfile(profile)
        try restrictPermissions(authURL, directory: false)
        var current = try loadRegistry()
        let identity = AccountIdentity(accountID: profile.accountID, email: profile.email)
        guard current.accounts.count < 100, !current.accounts.contains(where: { identity.matches($0) }) else {
            throw AccountStoreError.duplicateAccount
        }
        current.accounts.append(profile)
        try saveRegistry(current)
    }

    public func discardUnregisteredProfile(id: UUID) throws {
        guard try !loadRegistry().accounts.contains(where: { $0.id == id }) else { return }
        let directory = profileHome(id: id)
        if fileManager.fileExists(atPath: directory.path) { try removeProfileDirectory(directory) }
    }

    // Only a fingerprint of the last common version is persisted. A quota read may
    // rotate the saved credential without touching the Desktop copy, even on failure.
    private func digest(_ bytes: Data) throws -> String {
        #if os(Windows)
        var output = [UInt8](repeating: 0, count: 32)
        guard bytes.withUnsafeBytes({ switcher_digest($0.baseAddress, $0.count, &output) }) == 1
            else { throw AccountStoreError.activeCredentialMismatch }
        return output.map { String(format: "%02X", $0) }.joined()
        #else
        throw AccountStoreError.activeCredentialMismatch
        #endif
    }

    private func agree(_ id: UUID, _ bytes: Data) throws {
        let path = profileHome(id: id).appending(path: ".desk-common")
        let mark = Data(try digest(bytes).utf8)
        let old = try existingBytes(path)
        if old != mark { try checkedWrite(mark, to: path, replacing: old) }
    }

    // Returns the saved version to protect through rollback. Dates and file order
    // cannot decide which writer owns a change. Conflicts require a new confirmation.
    private func reconcile(_ id: UUID, live: Data, saved: Data?, approved: Bool) throws -> Data {
        let home = profileHome(id: id)
        let path = home.appending(path: "auth.json")
        guard try existingBytes(activeHomeURL.appending(path: "auth.json")) == live,
              try existingBytes(path) == saved else { throw AccountStoreError.activeCredentialMismatch }
        if live != saved {
            if !approved {
                guard let saved, let mark = try existingBytes(home.appending(path: ".desk-common")) else {
                    throw AccountStoreError.activeCredentialMismatch
                }
                if mark == Data(try digest(live).utf8) { return saved }
                guard mark == Data(try digest(saved).utf8) else { throw AccountStoreError.activeCredentialMismatch }
            }
            try checkedWrite(live, to: path, replacing: saved)
        }
        try agree(id, live)
        return live
    }

    // The confirmation binds the exact registry (including the workspace), row and file.
    private func verifyProof(_ proof: String?, id: UUID, data: Data?) throws {
        #if os(Windows)
        guard let registryBytes, let proof else { throw AccountStoreError.activeCredentialMismatch }
        let file = try data.map(digest) ?? "-"
        let expected = try digest(registryBytes) + ":" + id.uuidString + ":" + file
        guard expected == proof else { throw AccountStoreError.activeCredentialMismatch }
        #endif
    }

    // Only an absent file or the known empty placeholder is safe to discard.
    private func placeholder(_ data: Data?) -> Bool {
        guard let data else { return true }
        return (try? JSONSerialization.jsonObject(with: data) as? [String: Any])?.isEmpty == true
    }

    private func registerActiveIdentity(_ identity: AccountIdentity, credential bytes: Data, confirmed: Bool) throws {
        let current = try loadRegistry()
        try verifyRegistry()
        let matches = current.accounts.filter { identity.matches($0) }
        guard matches.count <= 1 else { throw AccountStoreError.duplicateAccount }
        if let profile = matches.first {
            guard profile.email == nil || identity.email != nil else { throw AccountStoreError.activeCredentialMismatch }
            let destination = profileHome(id: profile.id).appending(path: "auth.json")
            let previous = try existingBytes(destination)
            if confirmed && (importProof != nil || current.activeAccountID != profile.id || placeholder(previous)) {
                try verifyProof(importProof, id: profile.id, data: previous)
            }
            if previous != bytes {
                if let previous, let saved = try? CredentialIdentity.decode(previous) {
                    guard saved.matches(profile) else { throw AccountStoreError.activeCredentialMismatch }
                } else if !confirmed || !placeholder(previous) { throw AccountStoreError.targetCredentialMissing }
            }
            _ = try reconcile(profile.id, live: bytes, saved: previous, approved: confirmed && importProof != nil)
            if current.activeAccountID != profile.id { try commitActiveAccountID(profile.id) }
        } else {
            guard importProof == nil || !confirmed else { throw AccountStoreError.activeCredentialMismatch }
            let candidate = AccountProfile(id: UUID(), displayName: identity.suggestedDisplayName,
                email: identity.email, accountID: identity.accountID, createdAt: Date(), lastUsedAt: Date())
            try importProfile(candidate, credential: bytes)
        }
    }

    /// The live login determines the active profile. Identify and save the same credential bytes.
    public func syncActiveCredential() throws -> AccountRegistry {
        let allowRegistration = initialImportAllowed
        initialImportAllowed = false
        let current = try loadRegistry()
        guard activeCredentialExists() else {
            guard current.accounts.isEmpty else { throw AccountStoreError.activeCredentialMissing }
            return current
        }
        let bytes = try readChecked(activeHomeURL.appending(path: "auth.json"))
        guard let identity = try CredentialIdentity.decode(bytes) else {
            throw CodexClientError.identityUnavailable
        }
        if !allowRegistration {
            guard let active = current.accounts.first(where: { $0.id == current.activeAccountID }),
                  identity.matches(active) else { throw AccountStoreError.activeCredentialMismatch }
        }
        try withRegistryLock { try registerActiveIdentity(identity, credential: bytes, confirmed: allowRegistration) }
        return try loadRegistry()
    }

    public func removeAccount(id: UUID, damaged: Bool = false, proof: String?) throws {
        try withRegistryLock { try removeLocked(id: id, damaged: damaged, proof: proof) }
    }

    private func removeLocked(id: UUID, damaged: Bool, proof: String?) throws {
        var current = try loadRegistry()
        guard current.activeAccountID != id else {
            throw AccountStoreError.cannotRemoveActiveAccount
        }
        guard current.accounts.contains(where: { $0.id == id }) else {
            throw AccountStoreError.profileNotFound
        }
        try verifyRegistry()
        let target = try profile(id: id)
        let url = profileHome(id: id).appending(path: "auth.json")
        let before = try existingBytes(url)
        try verifyProof(proof, id: id, data: before)
        if let before, let identity = try? CredentialIdentity.decode(before) {
            guard !damaged, identity.matches(target) else { throw AccountStoreError.activeCredentialMismatch }
        } else if !damaged || !placeholder(before) { throw AccountStoreError.targetCredentialMissing }
        usageCache = nil
        var cache: UsageCache
        do { cache = try loadUsageCache() } catch { throw CacheUnavailable() }
        let previousCache = cache
        let previousVersion = cacheVersion
        cache.entries.removeAll(where: { $0.profileID == id })
        let folder = profileHome(id: id)
        let staged = pendingDirectory(id)
        let receipt = removalReceipt(id)
        try checkRemovalTree(folder)
        try checkPath(staged)
        guard !fileManager.fileExists(atPath: staged.path), let proof else {
            throw AccountStoreError.activeCredentialMismatch
        }
        // The registry is the commit point. Until then every file can be restored by one rename.
        let receiptBytes = Data(proof.utf8)
        if let abandoned = try existingBytes(receipt) {
            guard abandoned == receiptBytes else { throw AccountStoreError.activeCredentialMismatch }
        } else {
            try checkedWrite(receiptBytes, to: receipt, replacing: nil)
        }
        do {
            try moveDirectory(folder, staged)
        } catch {
            try? fileManager.removeItem(at: receipt)
            throw error
        }
        var replacedCache = false
        do {
            if damagedCache || needsCacheRewrite || previousCache.entries.count != cache.entries.count {
                do { try saveUsageCache(cache) } catch { throw CacheUnavailable() }
                replacedCache = true
            }
            try checkRemovalTree(staged)
            guard try existingBytes(staged.appending(path: "auth.json")) == before else {
                throw AccountStoreError.activeCredentialMismatch
            }
            current.accounts.removeAll(where: { $0.id == id })
            try saveRegistry(current)
        } catch {
            try moveDirectory(staged, folder)
            try? fileManager.removeItem(at: receipt)
            if replacedCache, let previousVersion {
                try checkedWrite(previousVersion, to: usageCacheURL, replacing: cacheVersion)
                usageCache = nil
            }
            throw error
        }
        // A sharing violation after commit must never resurrect a partially erased profile.
        try removeProfileDirectory(staged)
        try fileManager.removeItem(at: receipt)
    }

    private func pendingDirectory(_ id: UUID) -> URL {
        profilesURL.appending(path: ".desk-remove-" + id.uuidString, directoryHint: .isDirectory)
    }

    private func removalReceipt(_ id: UUID) -> URL {
        profilesURL.appending(path: ".desk-remove-" + id.uuidString + ".proof")
    }

    private func moveDirectory(_ source: URL, _ target: URL) throws {
        #if os(Windows)
        let status = switcher_move(source.path, target.path)
        guard status == 0 else { throw windowsError(status) }
        #else
        try fileManager.moveItem(at: source, to: target)
        #endif
    }

    private func checkRemovalTree(_ directory: URL) throws {
        #if os(Windows)
        let status = switcher_probe_delete(directory.path)
        guard status == 0 else { throw windowsError(status) }
        for child in try fileManager.contentsOfDirectory(at: directory, includingPropertiesForKeys: [.isDirectoryKey]) {
            try checkPath(child)
            if try child.resourceValues(forKeys: [.isDirectoryKey]).isDirectory == true {
                try checkRemovalTree(child)
            } else {
                let code = switcher_probe_delete(child.path)
                guard code == 0 else { throw windowsError(code) }
            }
        }
        #endif
    }

    public func savedVersion(id: UUID) throws -> Data {
        try verifyRegistry()
        let bytes = try readChecked(profileHome(id: id).appending(path: "auth.json"))
        guard let saved = try CredentialIdentity.decode(bytes), saved.matches(try profile(id: id))
            else { throw AccountStoreError.activeCredentialMismatch }
        return bytes
    }

    public func saveCurrentCredential(expected: Data) throws {
        expectedLive = nil
        installedLive = nil
        try withRegistryLock { try saveLocked(expected: expected) }
    }

    private func saveLocked(expected: Data) throws {
        let current = try loadRegistry()
        guard let activeID = current.activeAccountID else {
            throw AccountStoreError.activeProfileMissing
        }
        guard current.accounts.contains(where: { $0.id == activeID }) else {
            throw AccountStoreError.activeProfileMissing
        }
        let source = activeHomeURL.appending(path: "auth.json")
        guard fileManager.fileExists(atPath: source.path) else {
            throw AccountStoreError.activeCredentialMissing
        }
        let bytes = try readChecked(source)
        guard let identity = try CredentialIdentity.decode(bytes),
              identity.matches(try profile(id: activeID)) else { throw AccountStoreError.activeCredentialMismatch }
        guard try savedVersion(id: activeID) == expected, try readChecked(source) == bytes else {
            throw AccountStoreError.activeCredentialMismatch
        }
        rollbackSaved = try reconcile(activeID, live: bytes, saved: expected, approved: false)
        expectedLive = bytes
    }

    public func activateTargetCredential(id: UUID) throws {
        try withRegistryLock {
            installedLive = try installCredential(id: id, replacing: expectedLive, restoring: false)
        }
    }

    public func clearActiveCredential() throws {
        try withRegistryLock {
            let url = activeHomeURL.appending(path: "auth.json")
            guard let installedLive, try existingBytes(url) == installedLive else { throw AccountStoreError.activeCredentialMismatch }
            try fileManager.removeItem(at: url)
        }
    }

    public func restoreActiveCredential(id: UUID) throws {
        guard let installedLive else { throw AccountStoreError.activeCredentialMismatch }
        try withRegistryLock {
            _ = try installCredential(id: id, replacing: installedLive, restoring: true)
        }
    }

    public func validateSavedProfile(_ expected: AccountProfile) throws {
        let source = profileHome(id: expected.id).appending(path: "auth.json")
        guard let identity = try CredentialIdentity.decode(readChecked(source)), identity.matches(expected),
              expected.email == nil || identity.email != nil else { throw AccountStoreError.activeCredentialMismatch }
    }

    // A rate-limit read can refresh credentials. Never rotate the active
    // session in an independent copy of Desktop's credential store.
    func quotaHome(for expected: AccountProfile, activeID: UUID?) throws -> URL {
        try verifyRegistry()
        guard let activeID, try loadRegistry().activeAccountID == activeID else {
            throw AccountStoreError.activeCredentialMismatch
        }
        try validateSavedProfile(expected)
        if expected.id != activeID { return profileHome(id: expected.id) }
        let live = try readChecked(activeHomeURL.appending(path: "auth.json"))
        guard let identity = try CredentialIdentity.decode(live), identity.matches(expected),
              expected.email == nil || identity.email != nil else {
            throw AccountStoreError.activeCredentialMismatch
        }
        return activeHomeURL
    }

    private func installCredential(id: UUID, replacing previous: Data?, restoring: Bool) throws -> Data {
        let expected = try profile(id: id)
        let source = profileHome(id: id).appending(path: "auth.json")
        guard fileManager.fileExists(atPath: source.path) else {
            throw AccountStoreError.targetCredentialMissing
        }

        try checkPath(activeHomeURL)
        try fileManager.createDirectory(at: activeHomeURL, withIntermediateDirectories: true)
        let destination = activeHomeURL.appending(path: "auth.json")
        let bytes = try readChecked(source)
        guard let identity = try CredentialIdentity.decode(bytes), identity.matches(expected),
              expected.email == nil || identity.email != nil else { throw AccountStoreError.activeCredentialMismatch }
        if !restoring { try verifyRegistry() }
        guard (!restoring || bytes == rollbackSaved), try existingBytes(destination) == previous else {
            throw AccountStoreError.activeCredentialMismatch
        }
        let replacement = restoring ? expectedLive : bytes
        guard let replacement else { throw AccountStoreError.activeCredentialMismatch }
        if !restoring { try agree(id, bytes) }
        guard try readChecked(source) == bytes else { throw AccountStoreError.activeCredentialMismatch }
        try checkedWrite(replacement, to: destination, replacing: previous)
        return replacement
    }

    public func commitActiveAccountID(_ id: UUID) throws {
        var current = try loadRegistry()
        guard let index = current.accounts.firstIndex(where: { $0.id == id }) else {
            throw AccountStoreError.profileNotFound
        }
        if let installedLive {
            guard try existingBytes(activeHomeURL.appending(path: "auth.json")) == installedLive else {
                throw AccountStoreError.activeCredentialMismatch
            }
        }
        current.activeAccountID = id
        current.accounts[index].lastUsedAt = Date()
        try saveRegistry(current)
        installedLive = nil
        rollbackSaved = nil
        expectedLive = nil
    }

    private func saveRegistry(_ value: AccountRegistry) throws {
        try withRegistryLock {
            let bytes = try Self.encoder.encode(value)
            try verifyRegistry()
            try checkedWrite(bytes, to: accountsURL, replacing: registryBytes)
            registryBytes = bytes
            registry = value
        }
    }

    private func saveUsageCache(_ value: UsageCache) throws {
        try withRegistryLock {
            try verifyRegistry()
            let bytes = try Self.encoder.encode(value)
            guard bytes.count <= 524288, try existingBytes(usageCacheURL) == cacheVersion else {
                throw AccountStoreError.activeCredentialMismatch
            }
            if damagedCache, let original = cacheVersion {
                let copy = baseURL.appending(path: "usage-cache.invalid-" + UUID().uuidString + ".bak")
                try secureAtomicWrite(original, to: copy)
                guard try readChecked(copy) == original, try existingBytes(usageCacheURL) == original else {
                    throw AccountStoreError.activeCredentialMismatch
                }
            }
            try checkedWrite(bytes, to: usageCacheURL, replacing: cacheVersion)
            needsCacheRewrite = false
            cacheVersion = bytes
            damagedCache = false
            usageCache = value
        }
    }

    private func prepareDirectories() throws {
        try checkPath(baseURL)
        try checkPath(profilesURL)
        if !fileManager.fileExists(atPath: baseURL.path),
           let legacyBaseURL,
           fileManager.fileExists(atPath: legacyBaseURL.path) {
            try checkPath(legacyBaseURL)
            try fileManager.moveItem(at: legacyBaseURL, to: baseURL)
        }
        try fileManager.createDirectory(at: baseURL, withIntermediateDirectories: true)
        try restrictPermissions(baseURL, directory: true)
        try fileManager.createDirectory(at: profilesURL, withIntermediateDirectories: true)
        try restrictPermissions(profilesURL, directory: true)
    }

    private func checkPath(_ path: URL) throws {
        #if os(Windows)
        let error = switcher_check_path(path.path)
        guard error == 0 else { throw windowsError(error) }
        #endif
    }

    private func readChecked(_ path: URL) throws -> Data {
        try checkPath(path)
        return try Data(contentsOf: path)
    }

    private func removeProfileDirectory(_ path: URL) throws {
        #if os(Windows)
        func checkTree(_ directory: URL) throws {
            try checkPath(directory)
            for child in try fileManager.contentsOfDirectory(at: directory, includingPropertiesForKeys: [.isDirectoryKey]) {
                try checkPath(child)
                if try child.resourceValues(forKeys: [.isDirectoryKey]).isDirectory == true { try checkTree(child) }
            }
        }
        try checkTree(path)
        #endif
        try fileManager.removeItem(at: path)
    }

    private func checkedWrite(_ bytes: Data, to destination: URL, replacing old: Data?) throws {
        #if os(Windows)
        let status = bytes.withUnsafeBytes { buffer in
            (old ?? Data()).withUnsafeBytes { previous in
                switcher_checked_write(destination.path, buffer.baseAddress, buffer.count,
                                       previous.baseAddress, previous.count, old == nil ? 0 : 1)
            }
        }
        guard status == 0 else { throw windowsError(status) }
        #else
        guard try existingBytes(destination) == old else { throw AccountStoreError.activeCredentialMismatch }
        try secureAtomicWrite(bytes, to: destination)
        #endif
    }

    private func secureAtomicWrite(_ bytes: Data, to destination: URL) throws {
        #if os(Windows)
        let error = bytes.withUnsafeBytes { buffer in
            switcher_atomic_write(destination.path, buffer.baseAddress, buffer.count)
        }
        guard error == 0 else { throw windowsError(error) }
        #else
        let temporary = destination
            .deletingLastPathComponent()
            .appending(path: "\(destination.lastPathComponent).switcher-\(UUID().uuidString).tmp")
        let descriptor = Darwin.open(
            temporary.path,
            O_WRONLY | O_CREAT | O_EXCL,
            S_IRUSR | S_IWUSR
        )
        guard descriptor >= 0 else { throw currentPOSIXError() }

        do {
            try bytes.withUnsafeBytes { rawBuffer in
                guard let baseAddress = rawBuffer.baseAddress else { return }
                var offset = 0
                while offset < rawBuffer.count {
                    let count = Darwin.write(
                        descriptor,
                        baseAddress.advanced(by: offset),
                        rawBuffer.count - offset
                    )
                    guard count > 0 else { throw currentPOSIXError() }
                    offset += count
                }
            }
            guard Darwin.fsync(descriptor) == 0 else { throw currentPOSIXError() }
            guard Darwin.close(descriptor) == 0 else { throw currentPOSIXError() }
        } catch {
            _ = Darwin.close(descriptor)
            try? fileManager.removeItem(at: temporary)
            throw error
        }

        if Darwin.rename(temporary.path, destination.path) != 0 {
            let error = currentPOSIXError()
            try? fileManager.removeItem(at: temporary)
            throw error
        }
        #endif
    }

    private func restrictPermissions(_ path: URL, directory: Bool) throws {
        #if os(Windows)
        let error = switcher_restrict_path(path.path, directory ? 1 : 0)
        guard error == 0 else { throw windowsError(error) }
        #else
        try fileManager.setAttributes([.posixPermissions: directory ? 0o700 : 0o600], ofItemAtPath: path.path)
        #endif
    }

    #if os(Windows)
    private func windowsError(_ code: UInt32) -> NSError {
        NSError(domain: "CodexAccountSwitcher.Windows", code: Int(code), userInfo: [
            NSLocalizedDescriptionKey: "Windows could not access private account storage (error \(code)).",
        ])
    }
    #else
    private func currentPOSIXError() -> POSIXError {
        POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO)
    }
    #endif

    private func writeJSON<T: Encodable>(_ value: T, to destination: URL) throws {
        let bytes = try Self.encoder.encode(value)
        try secureAtomicWrite(bytes, to: destination)
    }

    private static let encoder: JSONEncoder = {
        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        return encoder
    }()

    private static let decoder: JSONDecoder = {
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        return decoder
    }()
}
