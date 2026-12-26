(() => {
    'use strict';

    if (window.__jellyfinRecentlyRated) {
        return;
    }
    window.__jellyfinRecentlyRated = true;

    const sectionSelector = '.JellyfinEnhancedRecentlyRated';
    const sectionId = 'JellyfinEnhancedRecentlyRated';
    const requests = new WeakMap();
    const queued = new WeakSet();
    let nextId = 0;

    function normalizeId(value) {
        return String(value || '').replace(/-/g, '').toLowerCase();
    }

    function reviewForItem(item) {
        const providers = item.ProviderIds || {};
        return {
            id: normalizeId(item.Id),
            author: providers.RecentlyRatedAuthor || 'Unknown user',
            rating: providers.RecentlyRatedRating || '',
            updatedAt: providers.RecentlyRatedUpdatedAt || '',
            content: providers.RecentlyRatedReview || item.Overview || ''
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

            const url = apiClient.getUrl('HomeScreen/Section/' + sectionId, {
                userId: userId,
                additionalData: 'recently-rated'
            });
            const response = await apiClient.getJSON(url);
            const reviews = new Map();
            (response.Items || []).forEach(item => {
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
            return '';
        }
        return new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' }).format(date);
    }

    function addFooter(card, review) {
        const cardBox = card.querySelector('.cardBox');
        if (!cardBox || cardBox.querySelector('.recently-rated-footer')) {
            return;
        }

        card.setAttribute('data-recently-rated-enhanced', 'true');
        const footer = document.createElement('div');
        footer.className = 'recently-rated-footer';

        const meta = document.createElement('div');
        meta.className = 'recently-rated-meta';
        const rating = document.createElement('span');
        rating.className = 'recently-rated-rating';
        rating.textContent = '★ ' + review.rating + '/5';
        rating.setAttribute('aria-label', 'Rated ' + review.rating + ' out of 5 stars');
        meta.appendChild(rating);

        const author = document.createElement('span');
        author.className = 'recently-rated-author';
        author.textContent = review.author;
        author.title = review.author;
        meta.appendChild(author);

        const formattedDate = formatDate(review.updatedAt);
        if (formattedDate) {
            const time = document.createElement('time');
            time.dateTime = review.updatedAt;
            time.textContent = formattedDate;
            meta.appendChild(time);
        }
        footer.appendChild(meta);

        const contentId = 'recently-rated-review-' + (++nextId);
        const content = document.createElement('div');
        content.className = 'recently-rated-review';
        content.id = contentId;
        content.textContent = review.content || 'No written review.';
        content.title = review.content;
        if (!review.content) {
            content.classList.add('recently-rated-empty');
        }
        footer.appendChild(content);

        if (review.content.length > 160 || review.content.includes('\n')) {
            const toggle = document.createElement('button');
            toggle.type = 'button';
            toggle.className = 'recently-rated-expand';
            toggle.textContent = 'Show more';
            toggle.setAttribute('aria-controls', contentId);
            toggle.setAttribute('aria-expanded', 'false');
            toggle.setAttribute('data-action', 'none');
            toggle.addEventListener('click', event => {
                event.preventDefault();
                event.stopPropagation();
                const expanded = content.classList.toggle('recently-rated-expanded');
                toggle.textContent = expanded ? 'Show less' : 'Show more';
                toggle.setAttribute('aria-expanded', String(expanded));
            });
            footer.appendChild(toggle);
        }

        cardBox.appendChild(footer);
    }

    async function enhance(section) {
        const cards = Array.from(section.querySelectorAll('.card[data-id]:not([data-recently-rated-enhanced])'));
        if (!cards.length) {
            return;
        }

        try {
            const reviews = await getReviews(section);
            cards.forEach(card => {
                if (!card.isConnected) {
                    return;
                }
                const review = reviews.get(normalizeId(card.getAttribute('data-id')));
                if (review) {
                    addFooter(card, review);
                }
            });
        } catch (error) {
            console.warn('Recently Rated: could not load review text', error);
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

    const observer = new MutationObserver(records => {
        records.forEach(record => {
            record.addedNodes.forEach(node => {
                findSections(node).forEach(schedule);
            });
        });
    });

    function start() {
        document.querySelectorAll(sectionSelector).forEach(schedule);
        observer.observe(document.body, { childList: true, subtree: true });
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', start, { once: true });
    } else {
        start();
    }
})();
