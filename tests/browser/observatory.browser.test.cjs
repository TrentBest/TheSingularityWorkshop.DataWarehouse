"use strict";

const assert = require("node:assert/strict");
const path = require("node:path");
const { pathToFileURL } = require("node:url");
const { after, before, test } = require("node:test");
const { chromium } = require("playwright");

let browser;
const siteUrl = pathToFileURL(path.resolve(__dirname, "../../site/index.html")).href;

before(async () => {
  browser = await chromium.launch({ headless: true });
});

after(async () => {
  await browser?.close();
});

async function openObservatory(options = {}) {
  const page = await browser.newPage(options);
  const pageErrors = [];
  page.on("pageerror", error => pageErrors.push(error.message));
  await page.goto(siteUrl);
  await page.locator("#arrival-skip").click();
  return { page, pageErrors };
}

test("arrival is skippable, replayable, keyboard dismissible, and restores focus", async () => {
  const page = await browser.newPage({ reducedMotion: "reduce" });
  await page.goto(siteUrl);
  assert.equal(await page.locator("#arrival").isVisible(), true);
  await page.locator("#arrival-next").click();
  assert.match(await page.locator("#arrival-count").textContent(), /02 \/ 05/);
  await page.keyboard.press("Escape");
  assert.equal(await page.locator("#arrival").isVisible(), false);
  assert.equal(await page.locator("#heading").evaluate(node => document.activeElement === node), true);
  await page.locator("#replay-arrival").click();
  assert.equal(await page.locator("#arrival").isVisible(), true);
  await page.locator("#arrival-skip").click();
  assert.equal(await page.locator(".wrap").getAttribute("inert"), null);
  await page.close();
});

test("all five labs render and the architecture scene controls expose selection", async () => {
  const { page, pageErrors } = await openObservatory();
  for (const id of ["allocator-grid", "identity-slots", "typed-slots", "growth-slots", "owner-slots"]) {
    assert.equal(await page.locator("#" + id).count(), 1, id);
  }
  assert.equal(await page.locator("#allocator-grid .page-cell").count(), 16);
  await page.locator('[data-scene="shelf"]').click();
  assert.equal(await page.locator('[data-scene="shelf"]').getAttribute("aria-pressed"), "true");
  assert.match(await page.locator("#name").textContent(), /DataShelf/);
  await page.locator('[data-layer="handle"]').click();
  assert.equal(await page.locator('[data-layer="handle"]').getAttribute("aria-pressed"), "true");
  assert.deepEqual(pageErrors, []);
  await page.close();
});

test("buddy allocation and generation handles demonstrate allocate, free, and stale rejection", async () => {
  const { page, pageErrors } = await openObservatory();
  await page.locator('[data-allocate="2"]').click();
  assert.match(await page.locator("#allocator-log").textContent(), /Allocated 4 page\(s\)/);
  await page.locator("#allocator-free").click();
  assert.match(await page.locator("#allocator-log").textContent(), /coalesced/);
  await page.locator("#identity-allocate").click();
  await page.locator("#identity-free").click();
  assert.equal(await page.locator("#identity-stale").isEnabled(), true);
  await page.locator("#identity-stale").click();
  assert.match(await page.locator("#identity-log").textContent(), /REJECTED as expected/);
  await page.locator("#identity-cross-shelf").click();
  assert.match(await page.locator("#identity-log").textContent(), /belongs to shelf 42/);
  assert.deepEqual(pageErrors, []);
  await page.close();
});

test("typed stride, shelf relocation, and deferred ownership release remain coherent", async () => {
  const { page, pageErrors } = await openObservatory();
  await page.locator("#typed-large").click();
  assert.equal(await page.locator("#typed-size").textContent(), "32 bytes");
  assert.equal(await page.locator("#typed-payload").textContent(), "128 bytes");
  assert.equal(await page.locator("#typed-address").textContent(), "96 bytes");
  assert.match(await page.locator("#typed-log").textContent(), /illustrative|AgentRecord/);
  await page.locator("#typed-small").click();
  assert.equal(await page.locator("#typed-address").textContent(), "48 bytes");

  await page.locator("#growth-capture").click();
  assert.match(await page.locator("#growth-ref").textContent(), /valid/);
  await page.locator("#growth-expand").click();
  assert.equal(await page.locator("#growth-ref").textContent(), "not captured");
  assert.match(await page.locator("#growth-log").textContent(), /Previous refs and raw addresses are invalid/);
  await page.locator("#growth-check").click();
  assert.match(await page.locator("#growth-log").textContent(), /still resolves after growth/);

  await page.locator("#owner-close-lake").click();
  assert.match(await page.locator("#owner-regions").textContent(), /retained/);
  await page.locator("#owner-dispose-a").click();
  await page.locator("#owner-dispose-b").click();
  assert.equal(await page.locator("#owner-regions").textContent(), "released");
  assert.deepEqual(pageErrors, []);
  await page.close();
});

test("keyboard focus remains visible and narrow viewports retain usable lab controls", async () => {
  const { page, pageErrors } = await openObservatory({ viewport: { width: 390, height: 844 } });
  await page.locator("#typed-small").focus();
  await page.keyboard.press("Tab");
  const focused = page.locator("#typed-large");
  assert.equal(await focused.evaluate(node => document.activeElement === node), true);
  assert.equal(await focused.evaluate(node => node.matches(":focus-visible")), true);
  const outline = await focused.evaluate(node => getComputedStyle(node).outlineStyle);
  assert.notEqual(outline, "none");
  assert.equal(await page.locator("#typed-large").isVisible(), true);
  assert.equal(await page.locator("#owner-reset").isVisible(), true);
  assert.deepEqual(pageErrors, []);
  await page.close();
});
