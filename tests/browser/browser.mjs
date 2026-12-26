import assert from "node:assert/strict";
import { mkdir } from "node:fs/promises";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright";

const base = (process.env.JELLYFIN_URL || "http://localhost:18096").replace(
    /\/$/,
    "",
);
const output = fileURLToPath(new URL("../../test-results/", import.meta.url));
await mkdir(output, { recursive: true });

const browser = await chromium.launch({
    headless: true,
    args: ["--no-sandbox"],
});
const page = await browser.newPage({ viewport: { width: 1440, height: 1100 } });
const consoleErrors = [];
page.on("pageerror", (error) => consoleErrors.push(error.message));
page.on("console", (message) => {
    if (message.type() === "error") {
        consoleErrors.push(message.text());
    }
});

try {
    const authorization =
        'MediaBrowser Client="Recently Rated Tests", App="Recently Rated Tests", Device="Playwright", DeviceId="recently-rated-playwright", Version="1.0.0"';
    const authenticationResponse = await fetch(
        `${base}/Users/AuthenticateByName`,
        {
            method: "POST",
            headers: {
                Authorization: authorization,
                "Content-Type": "application/json",
            },
            body: JSON.stringify({ Username: "viewer", Pw: "viewer-password" }),
        },
    );
    assert.equal(
        authenticationResponse.status,
        200,
        "Viewer authentication should succeed",
    );
    const authentication = await authenticationResponse.json();
    const publicInfo = await (await fetch(`${base}/System/Info/Public`)).json();
    const serverId = publicInfo.Id || publicInfo.id;
    const serverName = publicInfo.ServerName || publicInfo.serverName;
    const localAddress = publicInfo.LocalAddress || publicInfo.localAddress;
    const credentials = {
        Servers: [
            {
                DateLastAccessed: Date.now(),
                LastConnectionMode: 2,
                ManualAddress: base,
                manualAddressOnly: true,
                Name: serverName,
                Id: serverId,
                LocalAddress: localAddress,
                AccessToken: authentication.AccessToken,
                UserId: authentication.User.Id,
            },
        ],
    };
    await page.addInitScript((value) => {
        localStorage.setItem("jellyfin_credentials", JSON.stringify(value));
    }, credentials);
    await page.goto(`${base}/web/index.html#!/home.html`, {
        waitUntil: "domcontentloaded",
    });

    const section = page.locator(".JellyfinEnhancedRecentlyRated");
    await section
        .locator(".card[data-id]")
        .first()
        .waitFor({ state: "visible", timeout: 120000 });
    await section
        .locator(".recently-rated-footer")
        .first()
        .waitFor({ state: "visible", timeout: 60000 });
    assert.equal(
        await section.locator(".sectionTitle").textContent(),
        "Recently Rated",
    );

    const cards = section.locator(".card[data-id]");
    assert.equal(
        await cards.count(),
        5,
        "Regular viewer should see five accessible, visible reviews",
    );
    assert.equal(
        await section.locator(".recently-rated-footer").count(),
        5,
        "Every card should have review metadata",
    );

    const matrix = section
        .locator(".card")
        .filter({ hasText: "Latest viewer review" });
    assert.equal(await matrix.count(), 1);
    assert.equal(
        await matrix.locator(".recently-rated-review").textContent(),
        "Latest viewer review <safe>&sound",
        "Review markup must remain literal text",
    );
    assert.equal(
        await matrix.locator(".recently-rated-author").textContent(),
        "viewer",
    );
    assert.equal(
        await matrix.locator(".recently-rated-rating").textContent(),
        "★ 5.0/5",
    );
    assert.equal(
        await matrix.locator("safe").count(),
        0,
        "Review text must not create HTML elements",
    );

    const pilot = section
        .locator(".card")
        .filter({ hasText: "A fantastic pilot." });
    assert.equal(
        await pilot.locator(".recently-rated-expand").isVisible(),
        false,
        "Two lines fit without a Show more button",
    );

    const multiline = section
        .locator(".card")
        .filter({ hasText: "A classic series" });
    const toggle = multiline.locator(".recently-rated-expand");
    assert.equal(await toggle.textContent(), "Show more");
    await toggle.click();
    assert.equal(await toggle.getAttribute("aria-expanded"), "true");
    assert.equal(await toggle.textContent(), "Show less");
    assert.match(
        await multiline.locator(".recently-rated-review").getAttribute("class"),
        /recently-rated-expanded/,
    );
    assert.match(
        await multiline.locator(".recently-rated-review").textContent(),
        /Second line/,
    );
    await toggle.click();
    assert.equal(await toggle.getAttribute("aria-expanded"), "false");

    const ratingOnly = section
        .locator(".card")
        .filter({ hasText: "Fight Club" });
    assert.equal(
        await ratingOnly.locator(".recently-rated-review").textContent(),
        "No written review.",
    );
    assert.equal(
        await section
            .getByText("This review becomes hidden", { exact: true })
            .count(),
        0,
    );
    const time = matrix.locator("time");
    assert.equal(
        await time.textContent(),
        await time.evaluate((element) =>
            new Intl.DateTimeFormat("en-US", { dateStyle: "medium" }).format(
                new Date(element.dateTime),
            ),
        ),
    );

    await page.evaluate(() => {
        document.documentElement.lang = "cs-CZ";
    });
    await page.waitForFunction(
        () =>
            document.querySelector(
                ".JellyfinEnhancedRecentlyRated .sectionTitle",
            )?.textContent === "Nedávno hodnocené",
    );
    assert.equal(await toggle.textContent(), "Zobrazit více");
    assert.equal(
        await ratingOnly.locator(".recently-rated-review").textContent(),
        "Bez textové recenze.",
    );
    assert.equal(
        await matrix.locator(".recently-rated-rating").textContent(),
        "★ 5,0/5",
    );
    assert.equal(
        await matrix
            .locator(".recently-rated-rating")
            .getAttribute("aria-label"),
        "Hodnocení 5,0 z 5 hvězdiček",
    );
    assert.equal(
        await time.textContent(),
        await time.evaluate((element) =>
            new Intl.DateTimeFormat("cs-CZ", { dateStyle: "medium" }).format(
                new Date(element.dateTime),
            ),
        ),
    );
    await toggle.click();
    assert.equal(await toggle.textContent(), "Zobrazit méně");

    await page.screenshot({ path: join(output, "home.png"), fullPage: true });
    console.log(
        "PASS: Chromium rendered five cards, review text, ratings, authors, expansion, and safe text content",
    );
    if (consoleErrors.length) {
        console.log("Browser console errors (informational):", consoleErrors);
    }
} catch (error) {
    await page
        .screenshot({ path: join(output, "failure.png"), fullPage: true })
        .catch(() => {});
    console.error("Current URL:", page.url());
    console.error(
        "Section HTML:",
        await page
            .locator(".JellyfinEnhancedRecentlyRated")
            .innerHTML()
            .catch(() => "<not found>"),
    );
    console.error("Browser console errors:", consoleErrors);
    throw error;
} finally {
    await browser.close();
}
