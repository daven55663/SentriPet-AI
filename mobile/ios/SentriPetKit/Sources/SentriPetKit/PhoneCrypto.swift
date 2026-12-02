import CryptoKit
import Foundation

/// The phone's side of docs/phone-sync.md: the three values derived from the pairing secret (HKDF-SHA256, empty salt)
/// and the sealed message `0x01 ‖ nonce (12) ‖ ciphertext ‖ tag (16)` with the first byte as associated data.
/// mobile/shared/test-vectors.json checks it against the desktop.
public enum PhoneCrypto {
    public static let version: UInt8 = 1
    static let nonceSize = 12
    static let tagSize = 16

    public static func key(_ secret: Data) -> Data { hkdf(secret, info: "SentriPet phone v1 key", length: 32) }

    public static func channel(_ secret: Data) -> String { hkdf(secret, info: "SentriPet phone v1 channel", length: 16).hex }

    public static func token(_ secret: Data) -> String { b64url(hkdf(secret, info: "SentriPet phone v1 token", length: 32)) }

    /// HKDF-SHA256 (RFC 5869). An empty salt is HashLen zero bytes, which HMAC treats the same.
    public static func hkdf(_ ikm: Data, info: String, length: Int) -> Data {
        let key = HKDF<SHA256>.deriveKey(
            inputKeyMaterial: SymmetricKey(data: ikm), salt: Data(), info: Data(info.utf8), outputByteCount: length)
        return key.withUnsafeBytes { Data($0) }
    }

    /// Seals a message as the desktop does (the phone only opens them; this is for the tests and a later relay).
    public static func seal(key: Data, plaintext: Data, nonce: Data? = nil) throws -> Data {
        let n = nonce ?? randomBytes(nonceSize)
        let box = try AES.GCM.seal(
            plaintext, using: SymmetricKey(data: key), nonce: try AES.GCM.Nonce(data: n), authenticating: Data([version]))
        var out = Data([version])
        out.append(n)
        out.append(box.ciphertext)
        out.append(box.tag)
        return out
    }

    /// The plaintext, or nil when the message is not ours (another key, changed on the way, another version).
    public static func open(key: Data, envelope: Data) -> Data? {
        let e = [UInt8](envelope)
        guard e.count >= 1 + nonceSize + tagSize, e[0] == version else { return nil }
        do {
            let nonce = try AES.GCM.Nonce(data: Data(e[1..<(1 + nonceSize)]))
            let box = try AES.GCM.SealedBox(
                nonce: nonce,
                ciphertext: Data(e[(1 + nonceSize)..<(e.count - tagSize)]),
                tag: Data(e[(e.count - tagSize)...]))
            return try AES.GCM.open(box, using: SymmetricKey(data: key), authenticating: Data([version]))
        } catch {
            return nil
        }
    }

    /// What the relay keeps of a token: the SHA-256 of its ASCII text, lowercase hex.
    public static func tokenHash(_ token: String) -> String { Data(SHA256.hash(data: Data(token.utf8))).hex }

    public static func b64url(_ d: Data) -> String {
        d.base64EncodedString()
            .replacingOccurrences(of: "+", with: "-")
            .replacingOccurrences(of: "/", with: "_")
            .replacingOccurrences(of: "=", with: "")
    }

    /// Base64url with or without padding; nil for anything else.
    public static func fromB64url(_ s: String) -> Data? {
        var t = s.trimmingCharacters(in: .whitespacesAndNewlines)
        while t.hasSuffix("=") { t.removeLast() }
        guard t.allSatisfy({ $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "-" || $0 == "_") }) else { return nil }
        if t.count % 4 == 1 { return nil }
        t = t.replacingOccurrences(of: "-", with: "+").replacingOccurrences(of: "_", with: "/")
        t += String(repeating: "=", count: (4 - t.count % 4) % 4)
        return Data(base64Encoded: t)
    }

    static func randomBytes(_ n: Int) -> Data {
        var g = SystemRandomNumberGenerator()
        return Data((0..<n).map { _ in UInt8.random(in: 0...255, using: &g) })
    }
}

/// The four values the relay uses, derived from the remote pass the computer hands over on the same Wi-Fi
/// (docs/phone-sync.md, "Away from home"). The phone uses the key, the channel and the read token; the write token is
/// the computer's (here for the test vectors).
public struct RemoteKeys {
    public let key: Data
    public let channel: String
    public let read: String
    public let write: String

    public init(pass: Data) {
        key = PhoneCrypto.hkdf(pass, info: "SentriPet relay v1 key", length: 32)
        channel = PhoneCrypto.hkdf(pass, info: "SentriPet relay v1 channel", length: 16).hex
        read = PhoneCrypto.b64url(PhoneCrypto.hkdf(pass, info: "SentriPet relay v1 read", length: 32))
        write = PhoneCrypto.b64url(PhoneCrypto.hkdf(pass, info: "SentriPet relay v1 write", length: 32))
    }

    public var readHash: String { PhoneCrypto.tokenHash(read) }
}

extension Data {
    public var hex: String { map { String(format: "%02x", $0) }.joined() }

    public init?(hex: String) {
        let chars = Array(hex)
        guard chars.count % 2 == 0 else { return nil }
        var bytes = [UInt8]()
        var i = 0
        while i < chars.count {
            guard let b = UInt8(String(chars[i...(i + 1)]), radix: 16) else { return nil }
            bytes.append(b)
            i += 2
        }
        self.init(bytes)
    }
}
