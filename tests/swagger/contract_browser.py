"""Execute CC-04 regression and CC-05 smoke checks through Swagger, CI only."""
import json
import os
import pathlib
import re
import sys
from urllib.parse import urlsplit

from playwright.sync_api import expect, sync_playwright

BASE = "https://localhost:7252"
ACCOUNT = "/api/Account"
COMPANIES = "/api/companies"
CONTRACTS = COMPANIES + "/{companyId}/contracts"
LOCATIONS = COMPANIES + "/{companyId}/locations"
EMAIL = os.environ.get("SMARTCLEAN_PERF_EMAIL", "")
PASSWORD = os.environ.get("SMARTCLEAN_PERF_PASSWORD", "")
if os.environ.get("GITHUB_ACTIONS") != "true" or not EMAIL.endswith("@example.invalid") or not PASSWORD:
    raise SystemExit("Use only the isolated CI test environment and synthetic users.")
OUTPUT = pathlib.Path(sys.argv[1])
OUTPUT.mkdir(parents=True, exist_ok=True)
RESULTS = []

class Swagger:
    def __init__(self, browser):
        # The only target is the isolated HTTPS localhost server with its disposable certificate.
        self.context = browser.new_context(ignore_https_errors=True, viewport={"width": 1440, "height": 1000})
        self.page = self.context.new_page()
        self.page.set_default_timeout(12000)
        self.csrf = None

    def open(self):
        self.page.goto(BASE + "/swagger/index.html", wait_until="domcontentloaded")
        expect(self.page.locator(".opblock-tag").filter(has_text="Verträge").first).to_be_visible(timeout=20000)

    def call(self, label, method, path, status, params=None, body=None, query=None, csrf=True, capture=None):
        params, query = params or {}, query or {}
        self.open()
        # Swagger renders the original OpenAPI path (including path placeholders).
        op = self.page.locator(".opblock").filter(
            has=self.page.locator(".opblock-summary-path", has_text=re.compile("^" + re.escape(path) + "$"))
        ).filter(has=self.page.locator(".opblock-summary-method", has_text=re.compile("^" + method + "$")))
        expect(op).to_have_count(1)
        op.locator(".opblock-summary").click()
        op.get_by_role("button", name="Try it out", exact=True).click()

        def fill_param(name, value):
            field = op.locator(f'tr[data-param-name="{name}" i] input')
            expect(field).to_have_count(1)
            field.fill(str(value))

        for name, value in {**params, **query}.items():
            fill_param(name, value)

        if csrf and self.csrf and method in ("POST", "PUT", "DELETE", "PATCH"):
            fill_param("X-CSRF-TOKEN", self.csrf)
        if body is not None:
            op.locator("textarea.body-param__text").fill(json.dumps(body, ensure_ascii=False))
        target = path
        for key, value in params.items():
            target = target.replace("{" + key + "}", str(value))
        if "{" in target:
            raise AssertionError("Unfilled path parameter")
        # Capture the actual network response triggered by Execute (not a direct HTTP client).
        with self.page.expect_response(
            lambda r: urlsplit(r.url).path.lower() == target.lower()
            and r.request.method == method, timeout=18000
        ) as event:
            op.get_by_role("button", name="Execute", exact=True).click()
        response = event.value
        actual = response.status
        # The UI must also render the response status, not just receive it.
        expect(op.locator(".live-responses-table tbody tr td.response-col_status").first).to_contain_text(
            str(actual), timeout=12000
        )
        result = {"case": label, "method": method, "path": target,
                  "expected": status, "actual": actual, "pass": actual == status}
        RESULTS.append(result)
        print(f"{'PASS' if actual == status else 'FAIL'} | {label} | {method} {target} | expected {status}, actual {actual}", flush=True)
        if actual != status:
            raise AssertionError(f"{label}: expected {status}, got {actual}")
        try:
            payload = response.json()
        except ValueError:
            payload = None
        # Screenshots only of safe GET results. Never capture login or CSRF tokens.
        if capture:
            if method != "GET" or "csrf-token" in path:
                raise AssertionError("Unsafe screenshot target")
            op.screenshot(path=str(OUTPUT / capture))
        return payload, response.headers

    def login(self, email):
        data, _ = self.call("CSRF-Anfragetoken abrufen", "GET", ACCOUNT + "/csrf-token", 200)
        self.csrf = data["csrfToken"]
        self.call("Anmelden", "POST", ACCOUNT + "/login", 200, body={"email": email, "password": PASSWORD})
        data, _ = self.call("CSRF-Anfragetoken nach Anmeldung erneuern", "GET", ACCOUNT + "/csrf-token", 200)
        self.csrf = data["csrfToken"]

    def close(self):
        self.context.close()

def created_id(headers):
    location = urlsplit(headers["location"])
    if location.netloc not in ("", "localhost:7252"):
        raise AssertionError("Unexpected Location host")
    return int(location.path.rsplit("/", 1)[-1])

def run(browser):
    anonymous = Swagger(browser)
    try:
        anonymous.open()
        anonymous.page.screenshot(path=str(OUTPUT / "01-swagger-overview.png"))
        anonymous.call("Ohne Anmeldung", "GET", CONTRACTS, 401, params={"companyId": 1})
        anonymous.call("Mitarbeiterauswahl ohne Anmeldung", "GET", "/api/employees", 401)
    finally:
        anonymous.close()

    admin = Swagger(browser)
    try:
        admin.login("http-admin@example.invalid")
        address = {"street": "Test Street", "houseNumber": "10", "zipCode": "38518", "city": "Gifhorn"}
        _, h = admin.call("Unternehmen A erstellen", "POST", COMPANIES, 201,
                          body=dict(address, name="Swagger Vertragskunde A"))
        a = created_id(h)
        _, h = admin.call("Unternehmen B erstellen", "POST", COMPANIES, 201,
                          body=dict(address, name="Swagger Vertragskunde B"))
        b = created_id(h)
        _, h = admin.call("Standort A erstellen", "POST", LOCATIONS, 201, params={"companyId": a},
                          body=dict(address, name="Swagger Standort A"))
        la = created_id(h)
        _, h = admin.call("Standort B erstellen", "POST", LOCATIONS, 201, params={"companyId": b},
                          body=dict(address, name="Swagger Standort B"))
        lb = created_id(h)

        customer = Swagger(browser)
        try:
            customer.login(EMAIL)
            customer.call("Kunde darf keine Mitarbeiter abrufen", "GET", "/api/employees", 403)
            customer.call("Kunde darf keine Verträge abrufen", "GET", CONTRACTS, 403, params={"companyId": a})
            customer.call("Kunde darf keinen Vertrag erstellen", "POST", CONTRACTS, 403,
                          params={"companyId": a},
                          body={"contractNumber": "SWAGGER-FORBIDDEN", "startDate": "2027-01-01"})
        finally:
            customer.close()

        ca, cb = {"companyId": a}, {"companyId": b}
        data = {"contractNumber": "SWAGGER-CC04-A", "startDate": "2027-01-01", "endDate": "2027-12-31"}
        # Missing CSRF is deliberately not submitted through the UI because its input
        # is required and Swagger may block the request. HTTP regression tests cover it.
        admin.call("Ungültiges Vertragsende", "POST", CONTRACTS, 400, params=ca,
                   body=dict(data, endDate="2026-12-31"))
        created, headers = admin.call("Vertrag erstellen", "POST", CONTRACTS, 201, params=ca, body=data)
        contract = created["id"]
        assert created_id(headers) == contract
        detail = CONTRACTS + "/{contractId}"
        cp = dict(ca, contractId=contract)
        other = dict(cb, contractId=contract)
        item, _ = admin.call("Vertragsdetails abrufen", "GET", detail, 200, params=cp,
                             capture="02-vertrag-details.png")
        assert item["contractNumber"] == data["contractNumber"]
        assert item["status"] in (0, "Draft", "draft")
        assert item["currency"] == "EUR"
        admin.call("Doppelte Vertragsnummer ablehnen", "POST", CONTRACTS, 409, params=cb, body=data)
        admin.call("Fremden Vertrag nicht anzeigen", "GET", detail, 404, params=other)
        admin.call("Fremden Vertrag nicht bearbeiten", "PUT", detail, 404, params=other, body=data)
        items, _ = admin.call("Vertragsliste abrufen", "GET", CONTRACTS, 200, params=ca)
        assert items["totalCount"] == 1 and items["data"][0]["id"] == contract
        admin.call("Vertragsdaten bearbeiten", "PUT", detail, 200, params=cp,
                   body=dict(data, contractNumber="SWAGGER-CC04-UPDATED"))
        admin.call("Aktivierung ohne Standort ablehnen", "PUT", detail + "/status", 409, params=cp, body={"status": 1})
        admin.call("Unbekannten Status ablehnen", "PUT", detail + "/status", 400, params=cp, body={"status": 99})
        links = detail + "/locations"
        link_data = {"locationId": la, "agreedMonthlyRevenue": 500.50, "startDate": "2027-01-01", "endDate": "2027-12-31"}
        admin.call("Fremden Standort ablehnen", "POST", links, 404, params=cp,
                   body=dict(link_data, locationId=lb))
        admin.call("Negativen Monatsumsatz ablehnen", "POST", links, 400, params=cp,
                   body=dict(link_data, agreedMonthlyRevenue=-1))
        admin.call("Standortbeginn vor Vertragsbeginn ablehnen", "POST", links, 400, params=cp,
                   body=dict(link_data, startDate="2026-12-01"))
        linked, _ = admin.call("Standort dem Vertrag zuordnen", "POST", links, 201, params=cp, body=link_data)
        link_id = linked["id"]
        lp = dict(cp, contractLocationId=link_id)
        link_path = links + "/{contractLocationId}"
        admin.call("Doppelte Standortzuordnung ablehnen", "POST", links, 409, params=cp, body=link_data)
        page, _ = admin.call("Vertragsstandorte abrufen", "GET", links, 200, params=cp)
        assert page["totalCount"] == 1 and page["data"][0]["locationId"] == la
        admin.call("Monatsumsatz bearbeiten", "PUT", link_path, 200, params=lp,
                   body=dict(link_data, agreedMonthlyRevenue=650.25))
        page, _ = admin.call("Geänderten Umsatz kontrollieren", "GET", links, 200, params=cp,
                             capture="03-vertragsstandorte.png")
        assert page["data"][0]["agreedMonthlyRevenue"] == 650.25
        admin.call("Standort aus Entwurf entfernen", "DELETE", link_path, 200, params=lp)
        page, _ = admin.call("Leere Standortliste kontrollieren", "GET", links, 200, params=cp)
        assert page["totalCount"] == 0
        admin.call("Physischer Standort bleibt erhalten", "GET", LOCATIONS + "/{locationId}", 200,
                   params=dict(ca, locationId=la))
        linked, _ = admin.call("Standort erneut zuordnen", "POST", links, 201, params=cp, body=link_data)
        admin.call("Vertrag aktivieren", "PUT", detail + "/status", 200, params=cp, body={"status": 1})
        admin.call("Aktiven Vertragsstandort nicht entfernen", "DELETE", link_path, 409,
                   params=dict(cp, contractLocationId=linked["id"]))
        admin.call("Vertrag kündigen", "PUT", detail + "/status", 200, params=cp, body={"status": 3})
        admin.call("Gekündigten Vertrag nicht aktivieren", "PUT", detail + "/status", 409, params=cp, body={"status": 1})
        admin.call("Gekündigten Vertrag nicht bearbeiten", "PUT", detail, 409, params=cp, body=data)
        item, _ = admin.call("Endstatus kontrollieren", "GET", detail, 200, params=cp, capture="04-vertrag-gekuendigt.png")
        assert item["status"] in (3, "Terminated", "terminated")
        eligible, _ = admin.call("Mitarbeiter suchen", "GET", "/api/employees", 200,
                                 query={"search": "cc05-employee@example.invalid"})
        assert eligible["totalCount"] == 1
        employee = eligible["data"][0]["employeeUserId"]
        assignments = LOCATIONS + "/{locationId}/employee-assignments"
        assignment_params = dict(ca, locationId=la)
        assignment_data = {"employeeUserId": employee, "assignmentType": 0, "startDate": "2027-01-01"}
        created, headers = admin.call("Mitarbeiter zuordnen", "POST", assignments, 201,
                                      params=assignment_params, body=assignment_data)
        aid = created["id"]
        assert created_id(headers) == aid
        admin.call("Überlappende Zuordnung ablehnen", "POST", assignments, 409,
                   params=assignment_params, body=dict(assignment_data, startDate="2027-02-01"))
        page, _ = admin.call("Mitarbeiterzuordnungen abrufen", "GET", assignments, 200,
                            params=assignment_params)
        assert page["totalCount"] == 1 and page["data"][0]["employeeUserId"] == employee
        admin.call("Fremde Unternehmenszuordnung nicht anzeigen", "GET", assignments + "/{assignmentId}", 404,
                   params=dict(cb, locationId=la, assignmentId=aid))
        admin.call("Mitarbeiterzuordnung beenden", "PUT", assignments + "/{assignmentId}/end", 200,
                   params=dict(assignment_params, assignmentId=aid), body={"endDate": "2027-01-31"})
        page, _ = admin.call("Standorte des Mitarbeiters abrufen", "GET", "/api/employees/{employeeUserId}/location-assignments", 200,
                            params={"employeeUserId": employee})
        assert page["totalCount"] == 1 and page["data"][0]["endDate"] == "2027-01-31"

    finally:
        admin.close()

try:
    with sync_playwright() as playwright:
        channel = os.environ.get("SMARTCLEAN_SWAGGER_BROWSER_CHANNEL")
        browser = playwright.chromium.launch(headless=True, **({"channel": channel} if channel else {}))
        try:
            run(browser)
        finally:
            browser.close()
    print(f"PASS: {len(RESULTS)} actual Swagger UI Execute requests; every expected HTTP status and data assertion passed.", flush=True)
finally:
    (OUTPUT / "swagger-manual-results.json").write_text(json.dumps(RESULTS, ensure_ascii=False, indent=2))
