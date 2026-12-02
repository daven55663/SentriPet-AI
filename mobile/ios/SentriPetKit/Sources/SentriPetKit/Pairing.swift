import Foundation

/// A pairing with one computer: the secret from its QR code, its name and where it is on the LAN.
public struct Pairing: Equatable {
    public static let prefix = "sentripet://pair?"

    public let secret: Data
    public let name: String?
    public let lan: [String]

    public init(secret: Data, name: String?, lan: [String]) {
        self.secret = secret
        self.name = name
        self.lan = lan
    }

    /// `sentripet://pair?v=1&s=…&n=…&l=…` (docs/phone-sync.md), or nil when it is not one. Unknown parameters are ignored.
    public static func parse(_ link: String) -> Pairing? {
        let text = link.trimmingCharacters(in: .whitespacesAndNewlines)
        guard text.hasPrefix(prefix) else { return nil }
        var params: [String: String] = [:]
        for kv in text.dropFirst(prefix.count).split(separator: "&") {
            guard let i = kv.firstIndex(of: "="), i > kv.startIndex else { continue }
            let raw = String(kv[kv.index(after: i)...]).replacingOccurrences(of: "+", with: " ")
            guard let value = raw.removingPercentEncoding else { continue }
            params[String(kv[..<i])] = value
        }
        guard params["v"] == "1", let s = params["s"], let secret = PhoneCrypto.fromB64url(s), secret.count == 32 else {
            return nil
        }
        let lan = (params["l"] ?? "").split(separator: ",")
            .map { $0.trimmingCharacters(in: .whitespaces) }
            .filter { !$0.isEmpty }
        let name = params["n"].flatMap { $0.trimmingCharacters(in: .whitespaces).isEmpty ? nil : $0 }
        return Pairing(secret: secret, name: name, lan: lan)
    }
}
