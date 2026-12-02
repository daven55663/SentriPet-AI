package io.github.daven55663.sentripet

import com.sun.net.httpserver.HttpServer
import org.json.JSONObject
import org.junit.After
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.net.InetSocketAddress

/**
 * Away from home on the phone: the remote section of mobile/shared/test-vectors.json (the same values as the desktop,
 * the relay and the Node check), the relay's address, and the relay's answers against a stand-in relay on this machine.
 */
class RemoteTest {
    private val vectors: JSONObject by lazy {
        val candidates = listOf("../../shared/test-vectors.json", "../shared/test-vectors.json", "mobile/shared/test-vectors.json")
        val file = candidates.map(::File).firstOrNull { it.exists() } ?: error("test-vectors.json not found from " + File(".").absolutePath)
        JSONObject(file.readText())
    }
    private val remote get() = vectors.getJSONObject("remote")
    private val pass get() = PhoneCrypto.fromB64url(remote.getString("pass"))!!

    private var server: HttpServer? = null

    @After
    fun stop() {
        server?.stop(0)
    }

    @Test
    fun derivedValues() {
        assertEquals(32, pass.size)
        val keys = RemoteKeys(pass)
        assertEquals(remote.getString("relayKey"), keys.key.toHex())
        assertEquals(remote.getString("relayChannel"), keys.channel)
        assertEquals(remote.getString("readToken"), keys.read)
        assertEquals(remote.getString("writeToken"), keys.write)
        assertEquals(remote.getString("readHash"), keys.readHash)
        // the pairing secret and the pass give different keys: the relay key opens nothing from the LAN
        assertFalse(keys.key.contentEquals(PhoneCrypto.key(PhoneCrypto.fromB64url(vectors.getString("secret"))!!)))
    }

    @Test
    fun sealedNotification() {
        val n = remote.getJSONObject("notification")
        val key = RemoteKeys(pass).key
        val plain = n.getString("plaintext").toByteArray(Charsets.UTF_8)
        assertEquals(n.getString("envelope"), PhoneCrypto.b64url(PhoneCrypto.seal(key, plain, n.getString("nonce").hexToBytes())))
        val opened = PhoneCrypto.open(key, PhoneCrypto.fromB64url(n.getString("envelope"))!!)
        assertArrayEquals(plain, opened)
        val event = AgentEvent.parse(JSONObject(opened!!.toString(Charsets.UTF_8)))!!
        assertEquals("claude", event.provider)
        assertEquals("done", event.kind)
        // the pairing key cannot open it
        assertNull(PhoneCrypto.open(PhoneCrypto.key(PhoneCrypto.fromB64url(vectors.getString("secret"))!!), PhoneCrypto.fromB64url(n.getString("envelope"))!!))
    }

    @Test
    fun snapshotRemote() {
        val example = vectors.getJSONObject("snapshotExample")
        val s = Snapshot.parse(example.toString())!!
        val info = s.remote
        assertNotNull(info)
        assertArrayEquals(pass, info!!.pass)
        assertEquals("https://relay.example.com", info.relay)
        assertEquals(14, info.days)
        // the relay's copy has neither the pass nor the addresses
        val copy = JSONObject(example.toString()).apply { remove("remote"); remove("lan") }
        assertNull(Snapshot.parse(copy.toString())!!.remote)
        // not accepted: another length, a plain-http relay elsewhere, missing fields; days are kept within 1..14
        fun edited(f: JSONObject.() -> Unit) = Snapshot.parse(JSONObject(example.toString()).apply { getJSONObject("remote").f() }.toString())!!.remote
        assertNull(edited { put("pass", "AAAA") })
        assertNull(edited { put("relay", "http://relay.example.com") })
        assertNull(edited { remove("relay") })
        assertEquals(14, edited { put("days", 400) }!!.days)
        // the snapshot the app keeps in its files leaves the pass out
        val kept = JSONObject(Sync.withoutPass(example.toString()))
        assertFalse(kept.has("remote"))
        assertEquals(example.getString("updatedAt"), kept.getString("updatedAt"))
    }

    @Test
    fun relayAddress() {
        assertEquals("https://relay.example.com", RelayAddress.normalize("https://relay.example.com/"))
        assertEquals("https://example.com/sentripet", RelayAddress.normalize(" https://example.com/sentripet "))
        assertEquals("http://127.0.0.1:8787", RelayAddress.normalize("http://127.0.0.1:8787"))
        assertEquals("http://localhost:8787", RelayAddress.normalize("http://localhost:8787"))
        assertNull(RelayAddress.normalize("http://192.168.1.20:8787"))
        assertNull(RelayAddress.normalize("ftp://relay.example.com"))
        assertNull(RelayAddress.normalize("https://relay.example.com/?x=1"))
        assertNull(RelayAddress.normalize("https://relay.example.com/#x"))
        assertNull(RelayAddress.normalize("https://user@relay.example.com"))
        assertNull(RelayAddress.normalize("relay.example.com"))
        assertNull(RelayAddress.normalize(""))
    }

    @Test
    fun lease() {
        val now = 1_800_000_000_000L
        val r = RemoteState(pass, "https://relay.example.com", now + 3 * RemoteState.DAY)
        assertTrue(r.valid(now))
        assertFalse(r.endingSoon(now))
        assertTrue(r.endingSoon(now + 2 * RemoteState.DAY))
        assertFalse(r.valid(now + 3 * RemoteState.DAY))
        assertFalse(RemoteState(null, "https://relay.example.com", now + RemoteState.DAY).valid(now))
    }

    @Test
    fun whichProblem() {
        // a new key on the computer comes first
        assertEquals(Problem.Unauthorized, Sync.problem(Problem.Unauthorized, Problem.RelayEmpty, remoteExpired = false, local = true))
        // away (no LAN attempt): what the relay said
        assertEquals(Problem.RelayEmpty, Sync.problem(null, Problem.RelayEmpty, remoteExpired = false, local = false))
        assertEquals(Problem.RelayUnreachable, Sync.problem(null, Problem.RelayUnreachable, remoteExpired = false, local = false))
        assertEquals(Problem.RemoteExpired, Sync.problem(Problem.Unreachable, Problem.RemoteExpired, remoteExpired = false, local = true))
        // the relay could not be reached either: the computer's answer says more
        assertEquals(Problem.NotReady, Sync.problem(Problem.NotReady, Problem.RelayUnreachable, remoteExpired = false, local = true))
        // the pass ran out: away from the Wi-Fi that is the news; on it, the computer's problem
        assertEquals(Problem.RemoteExpired, Sync.problem(Problem.Unreachable, null, remoteExpired = true, local = false))
        assertEquals(Problem.Unreachable, Sync.problem(Problem.Unreachable, null, remoteExpired = true, local = true))
        assertEquals(Problem.NoAddress, Sync.problem(Problem.NoAddress, null, remoteExpired = false, local = false))
    }

    /** A stand-in relay: answers GET /v1/c/<channel>/snapshot with [status] and [body], checking the read token. */
    private fun relay(status: Int, body: ByteArray = ByteArray(0)): String {
        val keys = RemoteKeys(pass)
        val s = HttpServer.create(InetSocketAddress("127.0.0.1", 0), 0)
        s.createContext("/") { x ->
            val ok = x.requestURI.path == "/v1/c/${keys.channel}/snapshot" && x.requestHeaders.getFirst("Authorization") == "Bearer ${keys.read}"
            val code = if (ok) status else 401
            val bytes = if (ok) body else ByteArray(0)
            x.sendResponseHeaders(code, if (bytes.isEmpty()) -1 else bytes.size.toLong())
            if (bytes.isNotEmpty()) x.responseBody.use { it.write(bytes) } else x.close()
        }
        s.start()
        server = s
        return "http://127.0.0.1:${s.address.port}"
    }

    @Test
    fun relayFetch() {
        val keys = RemoteKeys(pass)
        val copy = JSONObject(vectors.getJSONObject("snapshotExample").toString()).apply { remove("remote"); remove("lan") }.toString()
        val url = relay(200, PhoneCrypto.seal(keys.key, copy.toByteArray(Charsets.UTF_8)))
        val r = RelayClient.fetch(RemoteState(pass, url, Long.MAX_VALUE))
        assertTrue(r is FetchResult.Ok)
        r as FetchResult.Ok
        assertEquals(RelayClient.FROM, r.from)
        assertEquals(vectors.getJSONObject("snapshotExample").getJSONArray("providers").length(), r.snapshot.providers.size)
        assertNull(r.snapshot.remote)
    }

    @Test
    fun relayAnswers() {
        fun problem(status: Int, body: ByteArray = ByteArray(0)): Problem? {
            val url = relay(status, body)
            val r = RelayClient.fetch(RemoteState(pass, url, Long.MAX_VALUE))
            server?.stop(0)
            server = null
            return (r as? FetchResult.Failed)?.problem
        }
        assertEquals(Problem.RelayEmpty, problem(404))
        assertEquals(Problem.RemoteExpired, problem(410))
        assertEquals(Problem.RelayUnreachable, problem(503))
        // sealed with another key (the pairing key): not ours
        val other = PhoneCrypto.key(PhoneCrypto.fromB64url(vectors.getString("secret"))!!)
        assertEquals(Problem.Unreadable, problem(200, PhoneCrypto.seal(other, "{}".toByteArray())))
        // a wrong token is refused like an expired pass (the stand-in answers 401 to another channel or token)
        val wrong = RemoteState(ByteArray(32) { 7 }, relay(200), Long.MAX_VALUE)
        assertEquals(Problem.RemoteExpired, (RelayClient.fetch(wrong) as FetchResult.Failed).problem)
        // nothing listening
        assertEquals(Problem.RelayUnreachable, (RelayClient.fetch(RemoteState(pass, "http://127.0.0.1:9", Long.MAX_VALUE)) as FetchResult.Failed).problem)
        // no pass any more
        assertEquals(Problem.RemoteExpired, (RelayClient.fetch(RemoteState(null, "http://127.0.0.1:9", 0)) as FetchResult.Failed).problem)
    }
}
