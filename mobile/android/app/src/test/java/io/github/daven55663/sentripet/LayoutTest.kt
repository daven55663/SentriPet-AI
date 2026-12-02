package io.github.daven55663.sentripet

import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.Instant

/** Which AIs are the main ones, and how their rings fit widgets of different sizes. */
class LayoutTest {
    private val now = Instant.parse("2026-12-02T10:00:00Z")

    private fun ai(id: String, left: Double?, hasData: Boolean = true, unlimited: Boolean = false) = Provider.parse(
        JSONObject().put("id", id).put("name", id.uppercase()).put("hasData", hasData).put("unlimited", unlimited)
            .put("remaining", left ?: JSONObject.NULL)
    )

    private val five = listOf(ai("a", 50.0), ai("b", null, hasData = false), ai("c", 20.0), ai("d", 90.0), ai("e", 5.0), ai("f", 70.0))

    @Test
    fun mainAisByDefaultAreTheFirstFourWithANumber() {
        assertEquals(listOf("a", "c", "d", "e"), MainAis.pick(five, null, now).map { it.id })
        // no limit is no number
        assertEquals(listOf("a"), MainAis.pick(listOf(ai("u", null, unlimited = true), ai("a", 50.0)), null, now).map { it.id })
    }

    @Test
    fun chosenAisKeepTheDesktopsOrder() {
        assertEquals(listOf("a", "b", "f"), MainAis.pick(five, listOf("f", "b", "a"), now).map { it.id })
        assertEquals(4, MainAis.pick(five, listOf("a", "b", "c", "d", "e", "f"), now).size)
    }

    @Test
    fun chosenAisThatAreGoneFallBackToTheDefault() {
        assertEquals(listOf("a", "c", "d", "e"), MainAis.pick(five, listOf("x"), now).map { it.id })
        assertEquals(listOf("a", "c", "d", "e"), MainAis.pick(five, emptyList(), now).map { it.id })
    }

    @Test
    fun squareWidgetIsTwoByTwo() {
        val p = WidgetGrid.plan(130f, 130f, 4)!!
        assertEquals(4, p.count); assertEquals(2, p.cols); assertEquals(2, p.rows); assertTrue(p.stacked)
        assertTrue(p.ring >= 40f)
    }

    @Test
    fun wideWidgetIsOneRow() {
        val p = WidgetGrid.plan(300f, 130f, 4)!!
        assertEquals(4, p.cols); assertEquals(1, p.rows); assertTrue(p.stacked)
        assertTrue(p.ring <= 84f)
    }

    @Test
    fun shortWidgetPutsTheNamesBesideSmallRings() {
        val p = WidgetGrid.plan(340f, 44f, 4)!!
        assertEquals(4, p.count); assertEquals(1, p.rows); assertFalse(p.stacked)
    }

    @Test
    fun tinyWidgetShowsFewerAndNothingWhenNothingFits() {
        val p = WidgetGrid.plan(150f, 44f, 4)
        assertNotNull(p)
        assertTrue(p!!.count < 4)
        assertNull(WidgetGrid.plan(30f, 20f, 4))
        assertEquals(1, WidgetGrid.plan(130f, 130f, 1)!!.count)
    }
}
