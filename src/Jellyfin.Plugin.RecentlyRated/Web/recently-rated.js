(() => {
    "use strict";

    if (window.__jellyfinRecentlyRated) {
        return;
    }
    window.__jellyfinRecentlyRated = true;

    const sectionSelector = ".JellyfinEnhancedRecentlyRated";
    const sectionId = "JellyfinEnhancedRecentlyRated";
    const translations = {
        en: {
            sectionTitle: "Recently Rated",
            unknownUser: "Unknown user",
            noWrittenReview: "No written review.",
            showMore: "Show more",
            showLess: "Show less",
            ratingLabel: "Rated {rating} out of 5 stars",
        },
        cs: {
            sectionTitle: "Nedávno hodnocené",
            unknownUser: "Neznámý uživatel",
            noWrittenReview: "Bez textové recenze.",
            showMore: "Zobrazit více",
            showLess: "Zobrazit méně",
            ratingLabel: "Hodnocení {rating} z 5 hvězdiček",
        },
    };
    const requests = new WeakMap();
    const queued = new WeakSet();
    const expandButtons = new WeakMap();
    const expandObserver = new ResizeObserver((entries) => {
        entries.forEach((entry) => updateExpandButton(entry.target));
    });
    let nextId = 0;

    function currentLocale() {
        return document.documentElement.lang || navigator.language || "en-US";
    }

    function translate(key) {
        const language = currentLocale().toLowerCase().startsWith("cs")
            ? "cs"
            : "en";
        return translations[language][key];
    }

    function normalizeId(value) {
        return String(value || "")
            .replace(/-/g, "")
            .toLowerCase();
    }

    function reviewForItem(item) {
        const providers = item.ProviderIds || {};
        return {
            id: normalizeId(item.Id),
            author: providers.RecentlyRatedAuthor || "",
            rating: providers.RecentlyRatedRating || "",
            updatedAt: providers.RecentlyRatedUpdatedAt || "",
            content: providers.RecentlyRatedReview || item.Overview || "",
        };
    }

    async function getReviews(section) {
        const apiClient = window.ApiClient;
        const userId = apiClient && apiClient.getCurrentUserId();
        const cached = requests.get(section);
        if (cached && cached.userId === userId) {
            return cached.promise;
        }

        const promise = (async () => {
            if (!userId) {
                return new Map();
            }

            const url = apiClient.getUrl("HomeScreen/Section/" + sectionId, {
                userId: userId,
                additionalData: "recently-rated",
            });
            const response = await apiClient.getJSON(url);
            const reviews = new Map();
            (response.Items || []).forEach((item) => {
                const review = reviewForItem(item);
                if (review.id) {
                    reviews.set(review.id, review);
                }
            });
            return reviews;
        })();

        requests.set(section, { userId, promise });
        try {
            return await promise;
        } catch (error) {
            if (requests.get(section)?.promise === promise) {
                requests.delete(section);
            }
            throw error;
        }
    }

    function formatDate(value) {
        const date = new Date(value);
        if (Number.isNaN(date.getTime())) {
            return "";
        }
        return new Intl.DateTimeFormat(currentLocale(), {
            dateStyle: "medium",
        }).format(date);
    }

    function formatRating(value) {
        if (value === "" || value === null || value === undefined) {
            return "";
        }
        const rating = Number(value);
        if (!Number.isFinite(rating)) {
            return String(value);
        }
        return new Intl.NumberFormat(currentLocale(), {
            minimumFractionDigits: 1,
            maximumFractionDigits: 1,
        }).format(rating);
    }

    function updateExpandButton(content) {
        const toggle = expandButtons.get(content);
        if (!toggle) {
            return;
        }

        if (toggle.getAttribute("aria-expanded") === "true") {
            toggle.hidden = false;
            return;
        }

        // Allow a one-pixel tolerance for subpixel line-height rounding.
        toggle.hidden = content.scrollHeight <= content.clientHeight + 1;
    }

    function localizeFooter(footer) {
        const rating = footer.querySelector(".recently-rated-rating");
        if (rating) {
            const value = formatRating(
                rating.getAttribute("data-recently-rated-rating"),
            );
            rating.textContent = "★ " + value + "/5";
            rating.setAttribute(
                "aria-label",
                translate("ratingLabel").replace("{rating}", value),
            );
        }

        const author = footer.querySelector(".recently-rated-author");
        if (author?.hasAttribute("data-recently-rated-unknown")) {
            author.textContent = translate("unknownUser");
            author.title = author.textContent;
        }

        const time = footer.querySelector("time");
        if (time) {
            time.textContent = formatDate(time.dateTime);
        }

        const content = footer.querySelector(".recently-rated-review");
        if (content?.classList.contains("recently-rated-empty")) {
            content.textContent = translate("noWrittenReview");
        }

        const toggle = footer.querySelector(".recently-rated-expand");
        if (toggle) {
            const expanded = toggle.getAttribute("aria-expanded") === "true";
            toggle.textContent = translate(expanded ? "showLess" : "showMore");
        }
    }

    function localizeSection(section) {
        const title = section.querySelector(".sectionTitle");
        if (title) {
            title.textContent = translate("sectionTitle");
        }
        section
            .querySelectorAll(".recently-rated-footer")
            .forEach(localizeFooter);
    }

    function addFooter(card, review) {
        const cardBox = card.querySelector(".cardBox");
        if (!cardBox || cardBox.querySelector(".recently-rated-footer")) {
            return;
        }

        card.setAttribute("data-recently-rated-enhanced", "true");
        const footer = document.createElement("div");
        footer.className = "recently-rated-footer";

        const meta = document.createElement("div");
        meta.className = "recently-rated-meta";
        const rating = document.createElement("span");
        rating.className = "recently-rated-rating";
        rating.setAttribute("data-recently-rated-rating", review.rating);
        meta.appendChild(rating);

        const author = document.createElement("span");
        author.className = "recently-rated-author";
        if (review.author) {
            author.textContent = review.author;
            author.title = review.author;
        } else {
            author.setAttribute("data-recently-rated-unknown", "true");
        }
        meta.appendChild(author);

        if (review.updatedAt) {
            const time = document.createElement("time");
            time.dateTime = review.updatedAt;
            meta.appendChild(time);
        }
        footer.appendChild(meta);

        const contentId = "recently-rated-review-" + ++nextId;
        const content = document.createElement("div");
        content.className = "recently-rated-review";
        content.id = contentId;
        content.textContent = review.content;
        content.title = review.content;
        if (!review.content) {
            content.classList.add("recently-rated-empty");
        }
        footer.appendChild(content);

        if (review.content) {
            const toggle = document.createElement("button");
            toggle.type = "button";
            toggle.className = "recently-rated-expand";
            toggle.hidden = true;
            toggle.setAttribute("aria-controls", contentId);
            toggle.setAttribute("aria-expanded", "false");
            toggle.setAttribute("data-action", "none");
            toggle.addEventListener("click", (event) => {
                event.preventDefault();
                event.stopPropagation();
                const expanded = content.classList.toggle(
                    "recently-rated-expanded",
                );
                toggle.textContent = translate(
                    expanded ? "showLess" : "showMore",
                );
                toggle.setAttribute("aria-expanded", String(expanded));
                updateExpandButton(content);
            });
            expandButtons.set(content, toggle);
            footer.appendChild(toggle);
        }

        localizeFooter(footer);
        cardBox.appendChild(footer);
        if (expandButtons.has(content)) {
            expandObserver.observe(content);
            updateExpandButton(content);
        }
    }

    async function enhance(section) {
        localizeSection(section);
        const cards = Array.from(
            section.querySelectorAll(
                ".card[data-id]:not([data-recently-rated-enhanced])",
            ),
        );
        if (!cards.length) {
            return;
        }

        try {
            const reviews = await getReviews(section);
            cards.forEach((card) => {
                if (!card.isConnected) {
                    return;
                }
                const review = reviews.get(
                    normalizeId(card.getAttribute("data-id")),
                );
                if (review) {
                    addFooter(card, review);
                }
            });
        } catch (error) {
            console.warn("Recently Rated: could not load review text", error);
        }
    }

    function schedule(section) {
        if (queued.has(section)) {
            return;
        }
        queued.add(section);
        setTimeout(() => {
            queued.delete(section);
            if (section.isConnected) {
                enhance(section);
            }
        }, 0);
    }

    function findSections(node) {
        if (!(node instanceof Element)) {
            return [];
        }
        const sections = [];
        if (node.matches(sectionSelector)) {
            sections.push(node);
        }
        sections.push(...node.querySelectorAll(sectionSelector));
        const parent = node.closest(sectionSelector);
        if (parent && !sections.includes(parent)) {
            sections.push(parent);
        }
        return sections;
    }

    function refreshLocalization() {
        document.querySelectorAll(sectionSelector).forEach(localizeSection);
    }

    const observer = new MutationObserver((records) => {
        records.forEach((record) => {
            record.addedNodes.forEach((node) => {
                findSections(node).forEach(schedule);
            });
        });
    });
    const languageObserver = new MutationObserver(refreshLocalization);

    function start() {
        refreshLocalization();
        document.querySelectorAll(sectionSelector).forEach(schedule);
        observer.observe(document.body, { childList: true, subtree: true });
        languageObserver.observe(document.documentElement, {
            attributes: true,
            attributeFilter: ["lang"],
        });
        window.addEventListener("languagechange", refreshLocalization);
    }

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", start, { once: true });
    } else {
        start();
    }
})();
