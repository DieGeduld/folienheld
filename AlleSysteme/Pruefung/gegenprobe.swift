// Unabhängige zweite Umsetzung des Handschlags mit Apples CryptoKit: swift gegenprobe.swift
// Rechnet mit festen Schlüsseln beide Muster durch. Die Ausgabe steht als Soll in Noise.cs dieser Prüfung. Die offiziellen Testdaten
// gibt es nur für Curve25519, hier geht es um P-256: 65 Byte lange Schlüssel, X-Koordinate als Geheimnis, Name kürzer als 32 Zeichen.
import CryptoKit
import Foundation

typealias Key = P256.KeyAgreement.PrivateKey
func hex(_ d: some Sequence<UInt8>) -> String { d.map { String(format: "%02x", $0) }.joined() }
func key(_ seed: String) -> Key { try! Key(rawRepresentation: Data(SHA256.hash(data: Data(seed.utf8)))) }
func agree(_ a: Key, _ b: P256.KeyAgreement.PublicKey) -> Data { try! a.sharedSecretFromKeyAgreement(with: b).withUnsafeBytes { Data($0) } }

struct Noise {
    var h: Data, ck: Data, k = SymmetricKey(size: .bits256)
    init(_ name: String, prologue: Data, s: Data?) {
        h = Data(name.utf8) + Data(count: 32 - name.utf8.count); ck = h
        hash(prologue)
        if let s { hash(s) }
    }
    mutating func hash(_ d: Data) { h = Data(SHA256.hash(data: h + d)) }
    func hkdf(_ input: Data, _ n: Int) -> [Data] {
        let temp = SymmetricKey(data: Data(HMAC<SHA256>.authenticationCode(for: input, using: SymmetricKey(data: ck))))
        var out: [Data] = []
        for i in 1...n { out.append(Data(HMAC<SHA256>.authenticationCode(for: (out.last ?? Data()) + [UInt8(i)], using: temp))) }
        return out
    }
    mutating func key(_ input: Data) { let o = hkdf(input, 2); ck = o[0]; k = SymmetricKey(data: o[1]) }
    mutating func psk(_ input: Data) { let o = hkdf(input, 3); ck = o[0]; hash(o[1]); k = SymmetricKey(data: o[2]) }
    mutating func seal(_ p: Data) -> Data { let c = lock(p, k, 0, h); hash(c); return c }
}
func lock(_ p: Data, _ k: SymmetricKey, _ n: UInt64, _ ad: Data) -> Data {
    let nonce = try! AES.GCM.Nonce(data: Data(count: 4) + withUnsafeBytes(of: n.bigEndian) { Data($0) })
    let box = try! AES.GCM.seal(p, using: k, nonce: nonce, authenticating: ad)
    return box.ciphertext + box.tag
}

let s = key("Rechner dauerhaft"), e = key("Rechner einmalig"), r = key("Handy einmalig")
let psk = Data(SHA256.hash(data: Data("gemeinsam".utf8)))
print("s ", hex(s.rawRepresentation)); print("e ", hex(e.rawRepresentation)); print("r ", hex(r.rawRepresentation)); print("psk ", hex(psk))
for pattern in ["NNpsk2", "KNpsk2"] {
    let known = pattern == "KNpsk2"
    var n = Noise("Noise_\(pattern)_P256_AESGCM_SHA256", prologue: Data("FH".utf8), s: known ? s.publicKey.x963Representation : nil)
    let first = e.publicKey.x963Representation
    n.hash(first); n.key(first)
    let one = first + n.seal(Data("eins".utf8))
    let second = r.publicKey.x963Representation
    n.hash(second); n.key(second); n.key(agree(r, e.publicKey))
    if known { n.key(agree(r, s.publicKey)) }
    n.psk(psk)
    let two = second + n.seal(Data("zwei".utf8))
    let out = n.hkdf(Data(), 3)
    print(pattern); print(" 1 ", hex(one)); print(" 2 ", hex(two)); print(" h ", hex(n.h)); print(" secret ", hex(out[2]))
    print(" toPhone#1 ", hex(lock(Data("drei".utf8), SymmetricKey(data: out[0]), 1, Data()))); print(" toComputer#0 ", hex(lock(Data("vier".utf8), SymmetricKey(data: out[1]), 0, Data())))
}
print("s öffentlich ", hex(s.publicKey.x963Representation.dropFirst()))
