import Foundation
#if os(Windows)
import SwitcherPlatform
#endif

// Identity metadata labels a local login; Codex still authenticates with the service.
public struct CredentialIdentity: CodexIdentityReading {
    public init() {}

    public func readIdentity(profileHome: URL) async throws -> AccountIdentity {
        try Task.checkCancellation()
        guard let identity = try Self.read(from: profileHome) else {
            throw CodexClientError.identityUnavailable
        }
        return identity
    }

    static func read(from home: URL) throws -> AccountIdentity? {
        let url = home.appending(path: "auth.json")
        guard FileManager.default.fileExists(atPath: url.path) else { return nil }
        #if os(Windows)
        guard switcher_check_path(url.path) == 0 else { throw CodexClientError.identityUnavailable }
        #endif
        return try decode(Data(contentsOf: url))
    }

    static func decode(_ data: Data) throws -> AccountIdentity? {
        do {
            let credential = try JSONDecoder().decode(Credential.self, from: data)
            guard data.count <= 524288, credential.auth_mode == nil || credential.auth_mode == "chatgpt",
                  let tokens = credential.tokens,
                  valid(tokens.access_token), valid(tokens.refresh_token), valid(tokens.id_token),
                  tokens.account_id == nil || valid(tokens.account_id) else { throw CodexClientError.identityUnavailable }
            let claims = try tokens.id_token.map(decodeClaims)
            if let explicit = nonempty(tokens.account_id), let embedded = nonempty(claims?.auth?.chatgpt_account_id),
               explicit != embedded { throw CodexClientError.identityUnavailable }
            guard let accountID = nonempty(tokens.account_id) ?? nonempty(claims?.auth?.chatgpt_account_id) else {
                return nil
            }
            guard valid(accountID), accountID.utf16.count <= 1024,
                  let email = claims?.email, valid(email), email.utf16.count <= 320 else {
                throw CodexClientError.identityUnavailable
            }
            return AccountIdentity(accountID: accountID, email: email)
        } catch {
            // Decoder diagnostics may contain credential contents. Expose only the failure category.
            throw CodexClientError.identityUnavailable
        }
    }

    private static func valid(_ value: String?) -> Bool {
        guard let value, !value.isEmpty else { return false }
        return value.rangeOfCharacter(from: CharacterSet.whitespacesAndNewlines.union(.controlCharacters)) == nil
    }

    private static func nonempty(_ value: String?) -> String? {
        guard let value, !value.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return nil }
        return value
    }

    private static func decodeClaims(_ token: String) throws -> Claims {
        let parts = token.split(separator: ".", omittingEmptySubsequences: false)
        guard parts.count == 3, parts.allSatisfy({ !$0.isEmpty }) else { throw CodexClientError.identityUnavailable }
        var payload = String(parts[1]).replacingOccurrences(of: "-", with: "+")
            .replacingOccurrences(of: "_", with: "/")
        payload += String(repeating: "=", count: (4 - payload.count % 4) % 4)
        guard let data = Data(base64Encoded: payload) else { throw CodexClientError.identityUnavailable }
        return try JSONDecoder().decode(Claims.self, from: data)
    }

    private struct Credential: Decodable { let auth_mode: String?; let tokens: Tokens? }
    private struct Tokens: Decodable {
        let account_id: String?
        let id_token: String?
        let access_token: String
        let refresh_token: String
    }
    private struct Claims: Decodable {
        let email: String?
        let auth: Auth?
        enum CodingKeys: String, CodingKey {
            case email
            case auth = "https://api.openai.com/auth"
        }
    }
    private struct Auth: Decodable { let chatgpt_account_id: String? }
}
