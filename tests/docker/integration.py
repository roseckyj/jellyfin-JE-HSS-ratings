#!/usr/bin/env python3
"""End-to-end API checks against the disposable Jellyfin Docker server."""

import json
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

BASE = os.environ.get("JELLYFIN_URL", "http://localhost:18096").rstrip("/")
CLIENT = 'MediaBrowser Client="Recently Rated Tests", App="Recently Rated Tests", Device="Docker", DeviceId="recently-rated-tests", Version="1.0.0"'


def request(method, path, body=None, token=None, query=None, expected=(200, 204)):
    url = BASE + path
    if query:
        url += "?" + urllib.parse.urlencode(query)
    data = None if body is None else json.dumps(body).encode()
    headers = {"Accept": "application/json"}
    authorization = CLIENT
    if token:
        authorization += f', Token="{token}"'
    headers["Authorization"] = authorization
    if data is not None:
        headers["Content-Type"] = "application/json"
    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=30) as response:
            raw = response.read()
            status = response.status
            content_type = response.headers.get("Content-Type", "")
    except urllib.error.HTTPError as error:
        status = error.code
        raw = error.read()
        content_type = error.headers.get("Content-Type", "")
    if status not in expected:
        raise AssertionError(f"{method} {url}: expected {expected}, got {status}: {raw.decode(errors='replace')}")
    if not raw:
        return None
    if "json" in content_type:
        return json.loads(raw)
    return raw.decode()


def authenticate(username, password):
    result = request(
        "POST",
        "/Users/AuthenticateByName",
        {"Username": username, "Pw": password},
    )
    return result["AccessToken"], result["User"]["Id"]


def wait_for(predicate, description, timeout=120):
    deadline = time.monotonic() + timeout
    last_error = None
    while time.monotonic() < deadline:
        try:
            value = predicate()
            if value:
                return value
        except Exception as error:  # Keep polling while the library/plugins initialize.
            last_error = error
        time.sleep(1)
    raise AssertionError(f"Timed out waiting for {description}: {last_error}")


def library_ready(admin_token, admin_id):
    result = request(
        "GET",
        f"/Users/{admin_id}/Items",
        token=admin_token,
        query={"recursive": "true", "fields": "ProviderIds", "limit": 100},
    )
    items = result["Items"]
    movies = [item for item in items if item["Type"] == "Movie"]
    series = [item for item in items if item["Type"] == "Series"]
    seasons = [item for item in items if item["Type"] == "Season"]
    episodes = [item for item in items if item["Type"] == "Episode"]
    movie_ids = {item.get("ProviderIds", {}).get("Tmdb") for item in movies}
    series_ids = {item.get("ProviderIds", {}).get("Tmdb") for item in series}
    if {"603", "550"}.issubset(movie_ids) and "1399" in series_ids and seasons and len(episodes) >= 2:
        return items
    return None


def add_library(name, collection_type, path, token):
    request(
        "POST",
        "/Library/VirtualFolders",
        {
            "LibraryOptions": {
                "EnableInternetProviders": False,
                "EnablePhotos": False,
                "EnableRealtimeMonitor": True,
                "MetadataSavers": ["Nfo"],
            },
        },
        token,
        {"name": name, "collectionType": collection_type, "paths": path, "refreshLibrary": "true"},
    )


def set_user_hidden(admin_token, user_id, hidden):
    user = request("GET", f"/Users/{user_id}", token=admin_token)
    policy = user["Policy"]
    policy["IsHidden"] = hidden
    request("POST", f"/Users/{user_id}/Policy", policy, admin_token)


def add_review(token, media_type, key, content, rating):
    request(
        "POST",
        f"/JellyfinEnhanced/reviews/{media_type}/{key}",
        {"Content": content, "Rating": rating},
        token,
    )


def section(token, user_id):
    return request(
        "GET",
        "/HomeScreen/Section/JellyfinEnhancedRecentlyRated",
        token=token,
        query={"userId": user_id, "additionalData": "recently-rated"},
    )


def home_section(token, user_id):
    result = request(
        "GET",
        "/HomeScreen/Sections",
        token=token,
        query={"userId": user_id},
    )
    return next((entry for entry in result["Items"] if entry["Section"] == "JellyfinEnhancedRecentlyRated"), None)


def item_keys(result):
    return [item["ProviderIds"].get("RecentlyRatedItemKey") for item in result["Items"]]


def main():
    public = wait_for(lambda: request("GET", "/System/Info/Public"), "Jellyfin startup")
    version = public.get("Version") or public.get("version")
    wizard_completed = public.get("StartupWizardCompleted", public.get("startupWizardCompleted"))
    assert version and version.startswith("12."), public
    if not wizard_completed:
        def configure_startup():
            request(
                "POST",
                "/Startup/Configuration",
                {"UICulture": "en-US", "MetadataCountryCode": "US", "PreferredMetadataLanguage": "en"},
            )
            return True

        wait_for(configure_startup, "Jellyfin startup-write API")
        request("GET", "/Startup/User")
        request("POST", "/Startup/User", {"Name": "admin", "Password": "test-password"})
        request("POST", "/Startup/Complete")

    admin_token, admin_id = authenticate("admin", "test-password")
    request("POST", "/Users/New", {"Name": "viewer", "Password": "viewer-password"}, admin_token)
    request("POST", "/Users/New", {"Name": "hidden", "Password": "hidden-password"}, admin_token)
    viewer_token, viewer_id = authenticate("viewer", "viewer-password")
    hidden_token, hidden_id = authenticate("hidden", "hidden-password")
    set_user_hidden(admin_token, admin_id, False)
    set_user_hidden(admin_token, viewer_id, False)

    add_library("Test Movies", "movies", "/media/Movies", admin_token)
    add_library("Test TV", "tvshows", "/media/TV", admin_token)
    items = wait_for(lambda: library_ready(admin_token, admin_id), "TMDB-indexed library items")
    print("Library items:", [(item["Name"], item["Type"], item.get("ProviderIds", {}).get("Tmdb")) for item in items])

    request(
        "POST",
        "/JellyfinEnhanced/admin/settings",
        {
            "Changes": {
                "ShowUserReviews": True,
                "HideReviewsFromHiddenUsers": True,
                "HideReviewsFromDisabledUsers": True,
            },
            "Expected": {},
        },
        admin_token,
    )

    add_review(admin_token, "movie", "603", "Older admin review", 3)
    add_review(viewer_token, "movie", "603", "Latest viewer review <safe>&sound", 5)
    add_review(admin_token, "movie", "550", "", 4)
    add_review(admin_token, "tv", "1399", "A classic series\nSecond line\nThird line\nFourth line", 4)
    add_review(admin_token, "tv", "1399:s1", "A strong season", 3.5)
    add_review(viewer_token, "tv", "1399:s1:e1", "A fantastic pilot.\nSecond line.", 5)
    add_review(viewer_token, "tv", "1399:s1:e2", "Text only must not appear", None)
    add_review(hidden_token, "tv", "1399:s1:e2", "This review becomes hidden", 2)

    set_user_hidden(admin_token, hidden_id, True)

    # Prime the per-user home-screen cache before registration when timing allows.
    # Registration must invalidate this cache rather than leave the row hidden.
    home_section(admin_token, admin_id)

    def registered():
        result = request(
            "GET",
            "/ModularHomeViews/Sections",
            token=admin_token,
        )
        return next((entry for entry in result["Items"] if entry["Section"] == "JellyfinEnhancedRecentlyRated"), None)

    registration = wait_for(registered, "Recently Rated section registration")
    print("Registered section:", registration)
    hss_config = request(
        "GET",
        "/Plugins/b8298e01-2697-407a-b44d-aa8dc795e850/Configuration",
        token=admin_token,
    )
    hss_config["Enabled"] = True
    request(
        "POST",
        "/Plugins/b8298e01-2697-407a-b44d-aa8dc795e850/Configuration",
        hss_config,
        admin_token,
    )
    visible = wait_for(
        lambda: home_section(admin_token, admin_id),
        "Recently Rated home-screen visibility after cache invalidation",
    )
    print("Visible section:", visible)
    status = request("GET", "/RecentlyRated/status", token=admin_token)
    assert status["jellyfinEnhancedLoaded"]
    assert status["homeScreenSectionsLoaded"]
    assert status["fileTransformationLoaded"]

    admin_result = wait_for(
        lambda: (result if len(result["Items"]) == 6 else None)
        if (result := section(admin_token, admin_id)) else None,
        "complete admin section results",
    )
    viewer_result = wait_for(
        lambda: (result if len(result["Items"]) == 5 else None)
        if (result := section(viewer_token, viewer_id)) else None,
        "complete viewer section results",
    )
    hidden_result = wait_for(
        lambda: (result if len(result["Items"]) == 6 else None)
        if (result := section(hidden_token, hidden_id)) else None,
        "hidden author's own review",
    )

    admin_keys = item_keys(admin_result)
    viewer_keys = item_keys(viewer_result)
    hidden_keys = item_keys(hidden_result)
    print("Admin row:", admin_keys)
    print("Viewer row:", viewer_keys)
    print("Hidden author row:", hidden_keys)

    assert len(admin_result["Items"]) == 6, admin_keys
    assert len(viewer_result["Items"]) == 5, viewer_keys
    assert len(hidden_result["Items"]) == 6, hidden_keys
    assert admin_keys.count("movie:603") == 1
    assert "tv:1399:s1:e2" in admin_keys
    assert "tv:1399:s1:e2" not in viewer_keys
    assert "tv:1399:s1:e2" in hidden_keys  # Authors always see their own review.
    assert all(key is not None for key in admin_keys)

    matrix = next(item for item in admin_result["Items"] if item["ProviderIds"]["RecentlyRatedItemKey"] == "movie:603")
    assert matrix["ProviderIds"]["RecentlyRatedReview"] == "Latest viewer review <safe>&sound"
    assert matrix["ProviderIds"]["RecentlyRatedAuthor"] == "viewer"
    assert matrix["ProviderIds"]["RecentlyRatedRating"] == "5.0"
    assert matrix["Overview"] == "Latest viewer review <safe>&sound"

    episode = next(item for item in viewer_result["Items"] if item["ProviderIds"]["RecentlyRatedItemKey"] == "tv:1399:s1:e1")
    assert episode["Type"] == "Episode"
    assert episode["ProviderIds"]["RecentlyRatedReview"] == "A fantastic pilot.\nSecond line."
    season = next(item for item in viewer_result["Items"] if item["ProviderIds"]["RecentlyRatedItemKey"] == "tv:1399:s1")
    assert season["Type"] == "Season"

    request("GET", "/HomeScreen/Section/JellyfinEnhancedRecentlyRated", query={"userId": admin_id}, expected=(401,))
    request(
        "GET",
        "/HomeScreen/Section/JellyfinEnhancedRecentlyRated",
        token=viewer_token,
        query={"userId": admin_id},
        expected=(403,),
    )

    index = request("GET", "/web/index.html", query={"recentlyRatedTest": "1"})
    assert "/RecentlyRated/recently-rated.js" in index
    assert "/RecentlyRated/recently-rated.css" in index
    script = request("GET", "/RecentlyRated/recently-rated.js")
    stylesheet = request("GET", "/RecentlyRated/recently-rated.css")
    assert "content.textContent" in script
    assert "recently-rated-footer" in stylesheet

    print("PASS: Jellyfin 12.4 API, registration, mapping, review text, visibility, and asset checks")


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        message = str(error).replace("%", "%25").replace("\r", "%0D").replace("\n", "%0A")
        print(f"::error::Integration test failure: {message}", file=sys.stderr)
        print(f"FAIL: {error}", file=sys.stderr)
        raise
