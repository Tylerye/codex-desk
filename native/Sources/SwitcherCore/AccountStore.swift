import Foundation
#if canImport(Darwin)
import Darwin
#endif
#if os(Windows)
import SwitcherPlatform
#endif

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
    private var usageCacheURL: URL { baseURL.appending(path: "usage-cache.json") }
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
        guard fileManager.fileExists(atPath: usageCacheURL.path) else {
            usageCache = .empty
            return .empty
        }
        let loaded = try Self.decoder.decode(UsageCache.self, from: readChecked(usageCacheURL))
        usageCache = loaded
        return loaded
    }

    public func cacheWeeklyUsage(_ usage: WeeklyUsage, profileID: UUID, fetchedAt: Date = Date(), pollID: UUID? = nil) throws {
        let registry = try loadRegistry()
        guard let expected = registry.accounts.first(where: { $0.id == profileID }) else { return }
        try validateSavedProfile(expected)
        var cache = try loadUsageCache()
        let entry = UsageCacheEntry(profileID: profileID, usage: usage, fetchedAt: fetchedAt, pollID: pollID)
        if let index = cache.entries.firstIndex(where: { $0.profileID == profileID }) {
            cache.entries[index] = entry
        } else {
            cache.entries.append(entry)
        }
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

    public func createProfileDirectory(id: UUID) throws -> URL {
        try prepareDirectories()
        let directory = profileHome(id: id)
        try checkPath(directory)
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

    // The confirmation binds the exact registry (including the workspace), row and file.
    private func verifyProof(_ proof: String?, id: UUID, data: Data?) throws {
        #if os(Windows)
        func digest(_ bytes: Data) throws -> String {
            var output = [UInt8](repeating: 0, count: 32)
            guard bytes.withUnsafeBytes({ switcher_digest($0.baseAddress, $0.count, &output) }) == 1
                else { throw AccountStoreError.activeCredentialMismatch }
            return output.map { String(format: "%02X", $0) }.joined()
        }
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
                guard try existingBytes(destination) == previous else { throw AccountStoreError.activeCredentialMismatch }
                try secureAtomicWrite(bytes, to: destination)
            }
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
        var cache = try loadUsageCache()
        let previousCache = cache
        cache.entries.removeAll(where: { $0.profileID == id })
        let original = current
        current.accounts.removeAll(where: { $0.id == id })
        try saveRegistry(current)
        var replacedCache = false
        do {
            if previousCache.entries.count != cache.entries.count {
                try saveUsageCache(cache)
                replacedCache = true
            }
            try verifyRegistry()
            guard try existingBytes(url) == before else { throw AccountStoreError.activeCredentialMismatch }
            try removeProfileDirectory(profileHome(id: id))
        } catch {
            let removalError = error
            do {
                try saveRegistry(original)
                if replacedCache { try saveUsageCache(previousCache) }
            } catch {
                throw NSError(domain: "CodexAccountSwitcher.AccountStore", code: 1, userInfo: [
                    NSLocalizedDescriptionKey: "\(removalError.localizedDescription) Restoring the account list also failed: \(error.localizedDescription)",
                ])
            }
            throw removalError
        }
    }

    public func savedVersion(id: UUID) throws -> Data {
        try verifyRegistry()
        let bytes = try readChecked(profileHome(id: id).appending(path: "auth.json"))
        guard let saved = try CredentialIdentity.decode(bytes), saved.matches(try profile(id: id))
            else { throw AccountStoreError.activeCredentialMismatch }
        return bytes
    }

    public func saveCurrentCredential(expected: Data) throws {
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
        if bytes != expected { try secureAtomicWrite(bytes, to: profileHome(id: activeID).appending(path: "auth.json")) }
    }

    public func activateTargetCredential(id: UUID) throws {
        try installCredential(id: id)
    }

    public func clearActiveCredential() throws {
        try checkPath(activeHomeURL.appending(path: "auth.json"))
        try fileManager.removeItem(at: activeHomeURL.appending(path: "auth.json"))
    }

    public func restoreActiveCredential(id: UUID) throws {
        try installCredential(id: id)
    }

    public func validateSavedProfile(_ expected: AccountProfile) throws {
        let source = profileHome(id: expected.id).appending(path: "auth.json")
        guard let identity = try CredentialIdentity.decode(readChecked(source)), identity.matches(expected),
              expected.email == nil || identity.email != nil else { throw AccountStoreError.activeCredentialMismatch }
    }

    private func installCredential(id: UUID) throws {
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
        try secureAtomicWrite(bytes, to: destination)
    }

    public func commitActiveAccountID(_ id: UUID) throws {
        var current = try loadRegistry()
        guard let index = current.accounts.firstIndex(where: { $0.id == id }) else {
            throw AccountStoreError.profileNotFound
        }
        current.activeAccountID = id
        current.accounts[index].lastUsedAt = Date()
        try saveRegistry(current)
    }

    private func saveRegistry(_ value: AccountRegistry) throws {
        try withRegistryLock {
            let bytes = try Self.encoder.encode(value)
            try verifyRegistry()
            try secureAtomicWrite(bytes, to: accountsURL)
            registryBytes = bytes
            registry = value
        }
    }

    private func saveUsageCache(_ value: UsageCache) throws {
        try writeJSON(value, to: usageCacheURL)
        usageCache = value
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
