package io.github.daven55663.sentripet

import org.json.JSONObject
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.time.Instant

/**
 * mobile/shared/test-vectors.json: the desktop (C#), the Node check (WebCrypto) and this app must all get the same
 * results — keys, sealed messages, rejected messages, the pairing link and the example snapshot.
 */
class SharedVectorsTest {
    private val vectors: JSONObject by lazy {
        val candidates = listOf("../../shared/test-vectors.json", "../shared/test-vectors.json", "mobile/shared/test-vectors.json")
        val file = candidates.map(::File).firstOrNull { it.exists() } ?: error("test-vectors.json not found from " + File(".").absolutePath)
        JSONObject(file.readText())
    }

    private val secret get() = PhoneCrypto.fromB64url(vectors.getString("secret"))!!

    @Test
    fun derivedValues() {
        assertEquals(32, secret.size)
        assertEquals(vectors.getString("key"), PhoneCrypto.key(secret).toHex())
        assertEquals(vectors.getString("channel"), PhoneCrypto.channel(secret))
        assertEquals(vectors.getString("token"), PhoneCrypto.token(secret))
    }

    @Test
    fun sealedMessages() {
        val key = PhoneCrypto.key(secret)
        val list = vectors.getJSONArray("sealed")
        assertTrue(list.length() >= 3)
        for (i in 0 until list.length()) {
            val x = list.getJSONObject(i)
            val plain = x.getString("plaintext").toByteArray(Charsets.UTF_8)
            val envelope = x.getString("envelope")
            assertEquals("seal #$i", envelope, PhoneCrypto.b64url(PhoneCrypto.seal(key, plain, x.getString("nonce").hexToBytes())))
            assertArrayEquals("open #$i", plain, PhoneCrypto.open(key, PhoneCrypto.fromB64url(envelope)!!))
        }
    }

    @Test
    fun rejectedMessages() {
        val key = PhoneCrypto.key(secret)
        val list = vectors.getJSONArray("rejected")
        assertTrue(list.length() >= 4)
        for (i in 0 until list.length()) {
            val x = list.getJSONObject(i)
            assertNull(x.getString("why"), PhoneCrypto.open(key, PhoneCrypto.fromB64url(x.getString("envelope"))!!))
        }
    }

    @Test
    fun pairingLink() {
        val p = vectors.getJSONObject("pairing")
        val pairing = Pairing.parse(p.getString("link"))
        assertNotNull(pairing)
        assertArrayEquals(secret, pairing!!.secret)
        assertEquals(p.getString("name"), pairing.name)
        val lan = p.getJSONArray("lan")
        assertEquals((0 until lan.length()).map { lan.getString(it) }, pairing.lan)
        assertNull(Pairing.parse("https://example.com/?s=1"))
        assertNull(Pairing.parse("sentripet://pair?v=2&s=" + vectors.getString("secret")))
        assertNull(Pairing.parse("sentripet://pair?v=1&s=AAAA"))
        assertEquals(emptyList<String>(), Pairing.parse("sentripet://pair?v=1&s=" + vectors.getString("secret") + "&x=future")!!.lan)
    }

    @Test
    fun exampleSnapshot() {
        val s = Snapshot.parse(vectors.getJSONObject("snapshotExample").toString())
        assertNotNull(s)
        s!!
        assertEquals(Instant.parse("2026-12-02T08:00:00Z"), s.updatedAt)
        assertEquals(listOf("192.168.1.20:47292"), s.lan)
        val claude = s.providers.first()
        assertEquals("Claude", claude.name)
        assertEquals(0xFFD97757, claude.color)
        assertEquals("Max 5x", claude.plan)
        assertEquals(58.3, claude.remaining!!, 0.001)
        assertEquals(2, claude.resetCredits)
        val five = claude.meters.first()
        assertEquals(300, five.windowMinutes)
        assertTrue(five.estimated)
        assertEquals(Instant.parse("2026-12-02T10:13:00Z"), five.resetsAt)
        val copilot = s.providers[1]
        assertFalse(copilot.hasData)
        assertNull(copilot.remainingAt(s.updatedAt))
        assertEquals(10, s.events.size)
        assertEquals("waiting", s.events.first().kind)
        assertNull(s.events.first().seconds)
    }

    @Test
    fun resetTimesCountOnThePhone() {
        val s = Snapshot.parse(vectors.getJSONObject("snapshotExample").toString())!!
        val claude = s.providers.first()
        assertEquals(58.3, claude.remainingAt(s.updatedAt)!!, 0.001)
        // after the 5-hour window's reset the weekly one (62 % left) is the tightest
        val later = Instant.parse("2026-12-02T10:14:00Z")
        assertTrue(claude.meters.first().hasReset(later))
        assertEquals(62.0, claude.remainingAt(later)!!, 0.001)
        assertEquals("seven_day", claude.tightest(later)!!.key)
    }

    @Test
    fun otherFormatsAreRefused() {
        assertNull(Snapshot.parse("{\"format\":\"something-else\",\"version\":1}"))
        assertNull(Snapshot.parse("{\"format\":\"sentripet-phone\",\"version\":2}"))
        assertNull(Snapshot.parse("not json"))
    }
}
