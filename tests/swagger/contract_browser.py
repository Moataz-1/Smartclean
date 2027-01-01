"""Execute CC-04 regression and CC-05 smoke checks through Swagger, CI only."""
import json
import base64
import struct
import zlib
import os
import pathlib
import re
import sys
from urllib.parse import urlsplit
from datetime import datetime, timedelta
from zoneinfo import ZoneInfo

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
            row = op.locator(f'tr[data-param-name="{name}" i]')
            field = row.locator("input, select")
            expect(field).to_have_count(1)
            if field.evaluate("(element) => element.tagName") == "SELECT":
                field.select_option(str(value))
            else:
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
        if response.headers.get("content-type", "").startswith("image/png"):
            png = response.body()
            assert png.startswith(b"\x89PNG\r\n\x1a\n")
            (OUTPUT / "smartclean-bewertungen.png").write_bytes(png)
            return None, response.headers
        if response.headers.get("content-type", "").startswith("application/pdf"):
            pdf = response.body()
            assert pdf.startswith(b"%PDF-1.4") and pdf.endswith(b"%%EOF\n")
            (OUTPUT / "smartclean-monatsbericht.pdf").write_bytes(pdf)
            return None, response.headers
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

def synthetic_png():
    def chunk(name, data):
        return struct.pack(">I", len(data)) + name + data + struct.pack(">I", zlib.crc32(name + data) & 0xFFFFFFFF)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", 1, 1, 8, 2, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(b"\x00\xff\xff\xff")) + chunk(b"IEND", b"")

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
        missing, _ = admin.call("Fremden Vertrag nicht anzeigen", "GET", detail, 404, params=other)
        assert missing["statusMessage"] == "Vertrag nicht gefunden"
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
        overlapping, _ = admin.call("Zweiten Vertragsentwurf erstellen", "POST", CONTRACTS, 201, params=ca,
                                    body=dict(data, contractNumber="SWAGGER-OVERLAP"))
        second_contract = dict(ca, contractId=overlapping["id"])
        admin.call("Standort im Entwurf zuordnen", "POST", links, 201, params=second_contract, body=link_data)
        admin.call("Überschneidenden Vertrag nicht aktivieren", "PUT", detail + "/status", 409, params=second_contract, body={"status": 1})
        admin.call("Vertrag kündigen", "PUT", detail + "/status", 200, params=cp, body={"status": 3})
        admin.call("Gekündigten Vertrag nicht aktivieren", "PUT", detail + "/status", 409, params=cp, body={"status": 1})
        admin.call("Gekündigten Vertrag nicht bearbeiten", "PUT", detail, 409, params=cp, body=data)
        item, _ = admin.call("Endstatus kontrollieren", "GET", detail, 200, params=cp, capture="04-vertrag-gekuendigt.png")
        assert item["status"] in (3, "Terminated", "terminated") and item["actualEndDate"] is not None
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

        # CC-05 acceptance: reproduce the remaining manual cases with synthetic
        # employees, companies and dates, through the actual Swagger browser UI.
        item, _ = admin.call("Beendete Zuordnung als Historie abrufen", "GET",
                             assignments + "/{assignmentId}", 200,
                             params=dict(assignment_params, assignmentId=aid))
        assert item["employeeUserId"] == employee and item["startDate"] == "2027-01-01"
        assert item["endDate"] == "2027-01-31"

        other_employee, _ = admin.call("Zweiten Mitarbeiter suchen", "GET", "/api/employees", 200,
                                        query={"search": "cc05-second-employee@example.invalid"})
        assert other_employee["totalCount"] == 1
        second = other_employee["data"][0]["employeeUserId"]
        assert second != employee
        created, _ = admin.call("Zweite Stammkraft am selben Standort", "POST", assignments, 201,
                                params=assignment_params, body=dict(assignment_data, employeeUserId=second))
        second_assignment = created["id"]

        backup_params = dict(cb, locationId=lb)
        backup, _ = admin.call("Mitarbeiter als Vertretung in anderem Unternehmen", "POST", assignments, 201,
                               params=backup_params, body=dict(assignment_data, assignmentType=1))
        backup_id = backup["id"]
        page, _ = admin.call("Zwei Standorte desselben Mitarbeiters", "GET",
                             "/api/employees/{employeeUserId}/location-assignments", 200,
                             params={"employeeUserId": employee})
        assert page["totalCount"] == 2
        assert {(x["companyId"], x["locationId"], x["assignmentType"]) for x in page["data"]} == {
            (a, la, 0), (b, lb, 1)}

        for date, expected_ids in (
            ("2027-01-30", {aid, second_assignment}),
            ("2027-01-31", {aid, second_assignment}),
            ("2027-02-01", {second_assignment}),
        ):
            page, _ = admin.call("Stichtagsfilter " + date, "GET", assignments, 200,
                                 params=assignment_params, query={"onDate": date},
                                 capture="05-stichtag.png" if date == "2027-02-01" else None)
            assert page["totalCount"] == len(expected_ids)
            assert {x["id"] for x in page["data"]} == expected_ids

        page, _ = admin.call("Vertretung bleibt nach Ende der Stammkraft erhalten", "GET",
                             "/api/employees/{employeeUserId}/location-assignments", 200,
                             params={"employeeUserId": employee}, query={"onDate": "2027-02-01"})
        assert page["totalCount"] == 1 and page["data"][0]["id"] == backup_id
        assert page["data"][0]["locationId"] == lb

        admin.call("Fremde Standortliste verweigern", "GET", assignments, 404,
                   params=dict(cb, locationId=la))
        admin.call("Fremde Zuordnung nicht beenden", "PUT", assignments + "/{assignmentId}/end", 404,
                   params=dict(cb, locationId=lb, assignmentId=aid), body={"endDate": "2027-01-15"})
        admin.call("Falsche Unternehmens-ID beim Anlegen", "POST", assignments, 404,
                   params=dict(cb, locationId=la), body=assignment_data)
        admin.call("Enddatum vor Startdatum ablehnen", "PUT", assignments + "/{assignmentId}/end", 400,
                   params=dict(assignment_params, assignmentId=aid), body={"endDate": "2026-12-31"})
        admin.call("Beendete Zuordnung nicht verlängern", "PUT", assignments + "/{assignmentId}/end", 409,
                   params=dict(assignment_params, assignmentId=aid), body={"endDate": "2027-03-01"})
        admin.call("Ungültige Datumsreihenfolge ablehnen", "POST", assignments, 400,
                   params=assignment_params, body=dict(assignment_data, endDate="2026-12-31"))
        admin.call("Unbekannte Zuordnungsart ablehnen", "POST", assignments, 400,
                   params=assignment_params, body=dict(assignment_data, assignmentType=99))
        admin.call("Nicht vorhandenen Mitarbeiter ablehnen", "POST", assignments, 404,
                   params=assignment_params, body=dict(assignment_data, employeeUserId="00000000-0000-0000-0000-000000000000"))

        admin.call("Enddatum ist einschließlich", "POST", assignments, 409,
                   params=assignment_params, body=dict(assignment_data, startDate="2027-01-31"))
        reassigned, _ = admin.call("Neuer Zeitraum ab Folgetag", "POST", assignments, 201,
                                    params=assignment_params, body=dict(assignment_data, startDate="2027-02-01"))
        page, _ = admin.call("Historie und neue Zuordnung getrennt", "GET", assignments, 200,
                             params=assignment_params, query={"onDate": "2027-02-01"})
        assert page["totalCount"] == 2
        assert {x["id"] for x in page["data"]} == {second_assignment, reassigned["id"]}

        admin.call("Standort deaktivieren", "PUT", LOCATIONS + "/{locationId}/status", 200,
                   params=backup_params, body={"isActive": False})
        admin.call("Zuordnung zu inaktivem Standort verhindern", "POST", assignments, 409,
                   params=backup_params, body=dict(assignment_data, employeeUserId=second))
        admin.call("Standort reaktivieren", "PUT", LOCATIONS + "/{locationId}/status", 200,
                   params=backup_params, body={"isActive": True})

        worker = Swagger(browser)
        try:
            worker.login("cc05-employee@example.invalid")
            worker.call("Mitarbeiter darf Verwaltung nicht lesen", "GET", assignments, 403,
                        params=assignment_params)
            worker.call("Mitarbeiter darf Zuordnung nicht erstellen", "POST", assignments, 403,
                        params=assignment_params, body=assignment_data)
            worker.call("Mitarbeiter darf Zuordnung nicht beenden", "PUT",
                        assignments + "/{assignmentId}/end", 403,
                        params=dict(assignment_params, assignmentId=aid), body={"endDate": "2027-01-15"})
        finally:
            worker.close()

        # CC-06–08: real workflow on two new sites of the same company,
        # using today's German calendar date and disposable test identities.
        today = datetime.now(ZoneInfo("Europe/Berlin")).date()
        tomorrow = today + timedelta(days=1)
        yesterday = today - timedelta(days=1)
        _, h = admin.call("CC08 Standort C erstellen", "POST", LOCATIONS, 201, params=ca,
                          body=dict(address, name="Swagger Reinigung C"))
        lc = created_id(h)
        _, h = admin.call("CC08 Standort D erstellen", "POST", LOCATIONS, 201, params=ca,
                          body=dict(address, name="Swagger Reinigung D"))
        ld = created_id(h)
        pc, pd = dict(ca, locationId=lc), dict(ca, locationId=ld)
        customer_id = "07b856e5-5fcd-4deb-96a2-63e5d0d74310"
        admin.call("Kunde dem Unternehmen zuordnen", "POST", COMPANIES + "/{id}/customers", 200,
                   params={"id": a}, body={"customerUserId": customer_id})
        members, _ = admin.call("Kundenzuordnung abrufen", "GET", COMPANIES + "/{id}/customers", 200,
                                params={"id": a})
        member = next(x["id"] for x in members["data"] if x["customerUserId"] == customer_id)
        for site in (pc, pd):
            admin.call("Kunde erhält Standortzugriff", "POST", LOCATIONS + "/{locationId}/customers", 200,
                       params=site, body={"companyCustomerId": member})
        previous_month = (today.replace(day=1) - timedelta(days=1)).replace(day=1)
        contract_body = {"contractNumber": "SWAGGER-CC08-A", "startDate": previous_month.isoformat()}
        contract_new, _ = admin.call("Aktiven Reinigungsvertrag vorbereiten", "POST", CONTRACTS, 201,
                                     params=ca, body=contract_body)
        cc = dict(ca, contractId=contract_new["id"])
        finance_links = {}
        for location in (lc, ld):
            linked, headers = admin.call("Vertragsstandort hinzufügen", "POST", CONTRACTS + "/{contractId}/locations", 201,
                       params=cc, body={"locationId": location, "agreedMonthlyRevenue": 500.00,
                                        "startDate": previous_month.isoformat()})
            finance_links[location] = linked["id"] if linked and "id" in linked else created_id(headers)
        admin.call("Reinigungsvertrag aktivieren", "PUT", CONTRACTS + "/{contractId}/status", 200,
                   params=cc, body={"status": 1})
        for worker_id in (employee, second):
            admin.call("Mitarbeiter für heutigen Standort einteilen", "POST", assignments, 201,
                       params=pc, body={"employeeUserId": worker_id, "assignmentType": 0, "startDate": today.isoformat()})
        admin.call("Mitarbeiter für morgigen Standort einteilen", "POST", assignments, 201,
                   params=pd, body={"employeeUserId": employee, "assignmentType": 1, "startDate": tomorrow.isoformat()})

        scoped = "/api/cleancheck/companies/{companyId}/locations/{locationId}"
        mine = "/api/cleancheck/me/locations"
        plans = scoped + "/plans"
        daily = scoped + "/daily-checklist"
        runs = scoped + "/executions"
        approve = plans + "/{planId}/approve"
        plan_data = {"workdays": [1, 2, 3, 4, 5, 6, 7], "items": [
            {"area": "Büro", "description": "Boden wischen", "frequency": 0},
            {"area": "Küche", "description": "Fläche reinigen", "frequency": 0}]}
        customer, worker, worker2, outsider = (Swagger(browser) for _ in range(4))
        try:
            customer.login(EMAIL)
            outsider.login("http-second@example.invalid")
            worker.login("cc05-employee@example.invalid")
            worker2.login("cc05-second-employee@example.invalid")
            # Financial month lifecycle via the actual German Swagger UI.
            months = CONTRACTS + "/{contractId}/months"
            finance_month_input = {"month": previous_month.isoformat()}
            customer.call("Finanzdaten sind für Kunden gesperrt", "GET", months, 403, params=cc)
            worker.call("Finanzdaten sind für Mitarbeiter gesperrt", "GET", months, 403, params=cc)
            admin.call("Finanzmonat mit fremdem Unternehmen ablehnen", "GET", months, 404, params=dict(cc, companyId=b))
            admin.call("Finanzmonat darf nicht in der Zukunft liegen", "POST", months, 400, params=cc,
                       body={"month": (today.replace(day=1) + timedelta(days=32)).replace(day=1).isoformat()})
            fm, _ = admin.call("Finanzmonat eröffnen", "POST", months, 201, params=cc, body=finance_month_input)
            assert fm["missingLocationCount"] == 2 and fm["maximumBonus"] == 0
            mp = dict(cc, contractMonthId=fm["id"])
            month_detail = months + "/{contractMonthId}"
            site_finances = month_detail + "/locations"
            site_finance = site_finances + "/{contractLocationId}"
            admin.call("Doppelten Finanzmonat ablehnen", "POST", months, 409, params=cc, body=finance_month_input)
            page, _ = admin.call("Noch fehlende Standortfinanzen anzeigen", "GET", site_finances, 200, params=mp)
            assert page["totalCount"] == 2 and all(x["finance"] is None for x in page["data"])
            fa, fb = (dict(mp, contractLocationId=finance_links[location]) for location in (lc, ld))
            admin.call("Unvollständigen Finanzmonat nicht abschließen", "PUT", month_detail + "/close", 409, params=mp)
            empty, _ = admin.call("Nicht erfassten Standort anzeigen", "GET", site_finance, 200, params=fa)
            assert empty["finance"] is None and empty["suggestedMonthlyRevenue"] == 500
            amounts = {"revenueNet": 1500, "employeeCosts": 400, "employerCosts": 50,
                       "materialCosts": 20, "transportCosts": 10, "otherAllocatedCosts": 20}
            first_finance, _ = admin.call("Standortgewinn 1000 Euro erfassen", "PUT", site_finance, 201, params=fa, body=amounts)
            assert first_finance["profitBeforeBonusAndTaxes"] == 1000 and first_finance["maximumBonus"] == 200
            again, _ = admin.call("Standortfinanzen ohne doppelten Eintrag aktualisieren", "PUT", site_finance, 200, params=fa, body=amounts)
            assert again["id"] == first_finance["id"]
            loss, _ = admin.call("Verluststandort ohne Prämienobergrenze erfassen", "PUT", site_finance, 201, params=fb, body=dict(amounts, revenueNet=100))
            assert loss["profitBeforeBonusAndTaxes"] == -400 and loss["maximumBonus"] == 0
            detail_finance, _ = admin.call("Prämienobergrenzen je Standort summieren", "GET", month_detail, 200, params=mp, capture="22-finanzmonat.png")
            assert detail_finance["profitBeforeBonusAndTaxes"] == 600 and detail_finance["maximumBonus"] == 200 and detail_finance["missingLocationCount"] == 0
            closed, _ = admin.call("Vollständigen Finanzmonat abschließen", "PUT", month_detail + "/close", 200, params=mp)
            assert closed["status"] == 1 and closed["closedByUserId"] and closed["closedAtUtc"]
            admin.call("Abgeschlossene Standortfinanzen bleiben unverändert", "PUT", site_finance, 409, params=fa, body=dict(amounts, revenueNet=0))
            admin.call("Doppelten Monatsabschluss ablehnen", "PUT", month_detail + "/close", 409, params=mp)
            page, _ = admin.call("Abgeschlossene Finanzmonate filtern", "GET", months, 200, params=cc, query={"status": 1})
            assert page["totalCount"] == 1 and page["data"][0]["maximumBonus"] == 200
            archived, _ = admin.call("Archivierte Standortfinanzen anzeigen", "GET", site_finance, 200, params=fa)
            assert archived["finance"]["revenueNet"] == 1500 and archived["suggestedMonthlyRevenue"] is None
            admin.call("Prämie ohne archivierten Bericht ablehnen", "POST",
                       "/api/cleancheck/companies/{companyId}/finances/{financeId}/bonus", 409,
                       params=dict(ca, financeId=first_finance["id"]))
            page, _ = customer.call("Kunde sieht zwei eigene Standorte", "GET", mine, 200,
                                    capture="06-eigene-standorte.png")
            assert page["totalCount"] == 2 and {x["locationId"] for x in page["data"]} == {lc, ld}
            customer.call("Nicht freigegebener Standort desselben Unternehmens", "GET", scoped, 404,
                          params=assignment_params)
            outsider.call("Fremder Kunde sieht keinen Standort", "GET", scoped, 404, params=pc)
            workers, _ = customer.call("Kunde sieht beide zugeordneten Mitarbeiter", "GET", scoped + "/employees", 200,
                                       params=pc)
            assert workers["totalCount"] == 2 and all("email" not in x and "employeeUserId" not in x for x in workers["data"])
            worker.call("Morgenstandort heute nicht zugänglich", "GET", scoped, 404, params=pd)
            worker.call("Morgenstandort in Vorschau", "GET", scoped, 200, params=pd, query={"onDate": tomorrow.isoformat()})
            worker.call("Morgenstandort nicht heute starten", "POST", runs, 404, params=pd)
            worker.call("Ohne genehmigte Checkliste kein Start", "POST", runs, 409, params=pc)
            outsider.call("Fremder Kunde darf keinen Plan anlegen", "POST", plans, 404, params=pc, body=plan_data)
            worker.call("Mitarbeiter darf keinen Plan anlegen", "POST", plans, 403, params=pc, body=plan_data)
            customer.call("Ungültige Arbeitstage ablehnen", "POST", plans, 400, params=pc, body=dict(plan_data, workdays=[1, 1]))
            draft, h = customer.call("Kunde erstellt Reinigungsplan", "POST", plans, 201, params=pc, body=plan_data)
            planid = draft["id"]
            assert created_id(h) == planid and draft["version"] == 1 and draft["effectiveFrom"] is None
            plan_params = dict(pc, planId=planid)
            customer.call("Kunde darf Entwurf nicht genehmigen", "PUT", approve, 403,
                          params=plan_params, body={"revision": draft["revision"], "effectiveFrom": today.isoformat()})
            worker.call("Entwurf darf noch nicht ausgeführt werden", "POST", runs, 409, params=pc)
            changed, _ = admin.call("Entwurf bearbeiten", "PUT", plans + "/{planId}", 200, params=plan_params,
                                    body=dict(plan_data, revision=draft["revision"]))
            assert changed["revision"] == draft["revision"] + 1
            customer.call("Veraltete Revision ablehnen", "PUT", plans + "/{planId}", 409, params=plan_params,
                          body=dict(plan_data, revision=draft["revision"]))
            accepted, _ = admin.call("Checkliste genehmigen", "PUT", approve, 200, params=plan_params,
                                     body={"revision": changed["revision"], "effectiveFrom": today.isoformat()})
            assert accepted["effectiveFrom"] == today.isoformat()
            customer.call("Genehmigten Plan nicht ändern", "PUT", plans + "/{planId}", 409, params=plan_params,
                          body=dict(plan_data, revision=accepted["revision"]))
            customer.call("Planübersicht des Standorts", "GET", plans, 200, params=pc)
            customer.call("Genehmigte Checkliste anzeigen", "GET", plans + "/{planId}", 200, params=plan_params,
                          capture="07-reinigungsplan.png")
            preview, _ = worker.call("Fällige Tagesaufgaben vor Start", "GET", daily, 200, params=pc)
            assert preview["executionId"] is None and preview["canStart"] and len(preview["items"]) == 2
            customer.call("Kunde darf Reinigung nicht starten", "POST", runs, 403, params=pc)
            first, _ = worker.call("Erster Mitarbeiter startet", "POST", runs, 201, params=pc)
            eid = first["executionId"]
            assert len(first["participants"]) == 1
            repeat, _ = worker.call("Wiederholter Start erzeugt keinen weiteren Datensatz", "POST", runs, 200, params=pc)
            assert repeat["executionId"] == eid and len(repeat["participants"]) == 1
            second_run, _ = worker2.call("Zweiter Mitarbeiter tritt bei", "POST", runs, 200, params=pc)
            assert second_run["executionId"] == eid and len(second_run["participants"]) == 2
            ep = dict(pc, executionId=eid)
            signature = runs + "/{executionId}/signature"
            checks = runs + "/{executionId}/checks/{checkId}"
            worker.call("Unvollständige Reinigung nicht bestätigen", "PUT", signature, 409,
                        params=ep, body={"confirmed": True})
            cid1, cid2 = (item["checkId"] for item in first["items"])
            worker.call("Erster Mitarbeiter erledigt Aufgabe", "PUT", checks, 200,
                        params=dict(ep, checkId=cid1), body={"isDone": True})
            worker2.call("Fremde Bestätigung nicht entfernen", "PUT", checks, 409,
                         params=dict(ep, checkId=cid1), body={"isDone": False})
            worker2.call("Zweiter Mitarbeiter erledigt Aufgabe", "PUT", checks, 200,
                         params=dict(ep, checkId=cid2), body={"isDone": True})
            signed, _ = worker.call("Erster Mitarbeiter unterschreibt", "PUT", signature, 200,
                                    params=ep, body={"confirmed": True})
            assert signed["completedAtUtc"] is None
            final, _ = worker2.call("Zweiter Mitarbeiter unterschreibt", "PUT", signature, 200,
                                    params=ep, body={"confirmed": True})
            assert final["completedAtUtc"] and final["completedOnTime"] is None
            assert all(p["signedAtUtc"] for p in final["participants"])
            assert len({x["checkedByParticipantId"] for x in final["items"]}) == 2
            excuse_path = scoped + "/executions/{executionId}/participants/{participantId}/excuse"
            excuse_params = dict(pc, executionId=eid, participantId=final["participants"][0]["id"])
            worker.call("Mitarbeiter darf nicht entschuldigen", "PUT", excuse_path, 403, params=excuse_params, body={"reason": "Test"})
            admin.call("Unterzeichneten Teilnehmer nicht entschuldigen", "PUT", excuse_path, 409, params=excuse_params, body={"reason": "Test"})
            customer.call("Reinigung nach Abschluss nicht ändern", "PUT", checks, 403,
                          params=dict(ep, checkId=cid1), body={"isDone": False})
            worker.call("Abgeschlossene Reinigung unveränderlich", "PUT", checks, 409,
                        params=dict(ep, checkId=cid1), body={"isDone": False})
            visible, _ = customer.call("Kunde sieht abgeschlossene Reinigung", "GET", daily, 200,
                                       params=pc, capture="08-abgeschlossene-reinigung.png")
            assert visible["executionId"] == eid and visible["completedAtUtc"] == final["completedAtUtc"]
            outsider.call("Fremde Reinigung bleibt verborgen", "GET", daily, 404, params=pc)
            change, _ = customer.call("Änderungsanfrage als neue Version", "POST", plans, 201, params=pc,
                                      body=dict(plan_data, basedOnPlanId=planid))
            assert change["version"] == 2
            admin.call("Neue Version gilt ab morgen", "PUT", approve, 200, params=dict(pc, planId=change["id"]),
                       body={"revision": change["revision"], "effectiveFrom": tomorrow.isoformat()})
            history, _ = customer.call("Historie behält ursprüngliche Planversion", "GET", daily, 200, params=pc)
            assert history["planId"] == planid and history["executionId"] == eid
            upcoming, _ = worker.call("Neue Version in Vorschau", "GET", daily, 200, params=pc,
                                      query={"onDate": tomorrow.isoformat()})
            assert upcoming["planId"] == change["id"] and upcoming["executionId"] is None and not upcoming["canStart"]
            # CC-09–11: completed calendar periods, scoped evaluations,
            # explicit public consent and anonymous read-only page.
            schedule = "/api/cleancheck/evaluation-schedule"
            evaluations = scoped + "/evaluations"
            pub = evaluations + "/{evaluationId}/publication"
            reviews = "/api/cleancheck/public/reviews"
            past_week = today - timedelta(days=today.weekday() + 7)
            week = {"kind": 0, "periodStart": past_week.isoformat(), "stars": 4,
                    "comment": "Interner Wochenhinweis"}
            month = {"kind": 1, "periodStart": previous_month.isoformat(), "stars": 2,
                     "cleanlinessStars": 2, "thoroughnessStars": 3, "checklistStars": 2,
                     "comment": "Nur intern", "consentToPublish": True, "publicComment": "Öffentlicher Hinweis"}
            visitor = Swagger(browser)
            try:
                empty, _ = visitor.call("Anonyme öffentliche Seite zunächst leer", "GET", reviews, 200)
                assert empty["totalCount"] == 0
                visitor.csrf = visitor.call("Anonymer CSRF-Anfragetoken", "GET", ACCOUNT + "/csrf-token", 200)[0]["csrfToken"]
                visitor.call("Besucher darf keine Bewertung abgeben", "POST", evaluations, 401, params=pc, body=week)
                visitor.call("Ein gemeinsamer QR-Code", "GET", reviews + "/qr", 200)
                due, _ = customer.call("Monatsbewertung je Vertragsstandort fällig", "GET", schedule, 200,
                                       capture="09-bewertungszeitraum.png")
                assert {x["locationId"] for x in due["data"]} == {lc, ld}
                assert all(x["required"] and x["canSubmit"] for x in due["data"])
                outsider.call("Fremde Bewertung ablehnen", "POST", evaluations, 404, params=pc, body=week)
                worker.call("Mitarbeiter darf keine Kundenbewertung abgeben", "POST", evaluations, 403, params=pc, body=week)
                customer.call("Ungültige Sterne ablehnen", "POST", evaluations, 400, params=pc, body=dict(week, stars=6))
                customer.call("Wochenbewertung freiwillig abgeben", "POST", evaluations, 201, params=pc, body=week)
                customer.call("Doppelte Wochenbewertung ablehnen", "POST", evaluations, 409, params=pc, body=week)
                rated, _ = customer.call("Detaillierte Monatsbewertung mit Einwilligung", "POST", evaluations, 201, params=pc, body=month)
                assert rated["publication"] == 1
                ep = dict(pc, evaluationId=rated["id"])
                visitor.call("Nicht freigegebene Bewertung bleibt unsichtbar", "GET", reviews, 200)
                customer.call("Kunde darf selbst nicht veröffentlichen", "PUT", pub, 403, params=ep,
                              body={"publish": True, "revision": rated["revision"]})
                published, _ = admin.call("Administrator veröffentlicht freigegebene Monatsbewertung", "PUT", pub, 200,
                                          params=ep, body={"publish": True, "revision": rated["revision"]})
                page, _ = visitor.call("Öffentliche Bewertung anonymisiert", "GET", reviews, 200, capture="11-oeffentliche-bewertung.png")
                assert page["totalCount"] == 1 and page["averageStars"] == 2
                assert set(page["data"][0]) == {"month", "stars", "comment"} and page["data"][0]["comment"] == "Öffentlicher Hinweis"
                internal, _ = customer.call("Kunde sieht private Bewertungen am Standort", "GET", evaluations, 200, params=pc)
                assert internal["totalCount"] == 2
                worker_history, _ = worker.call("Mitarbeiter sieht keine fremden Bewertungszeiträume", "GET", evaluations, 200, params=pc)
                assert worker_history["totalCount"] == 0
                publication_params = ep
                publication_revision = published["revision"]
            finally:
                visitor.close()
            # CC-12–14: complaint state machine, repeated issue escalation and private office inspection.
            complaints = scoped + "/complaints"
            complaint = {"category": 3, "title": "Boden nicht sauber", "description": "Bitte nacharbeiten", "executionId": eid}
            outsider.call("Fremde Reklamation blockiert", "POST", complaints, 404, params=pc, body=complaint)
            customer.call("Urgente Meldung telefonisch", "POST", complaints, 400, params=pc, body=dict(complaint, urgent=True))
            opened, _ = customer.call("Kunde erfasst Reklamation", "POST", complaints, 201, params=pc, body=complaint)
            cpq = dict(pc, complaintId=opened["id"])
            status = complaints + "/{complaintId}/status"
            ack, _ = admin.call("Administrator bestätigt Reklamation", "PUT", status, 200, params=cpq, body={"revision": opened["revision"], "status": 1})
            assert ack["firstResponseAtUtc"]
            assigned, _ = admin.call("Verantwortlichen Mitarbeiter zuordnen", "PUT", complaints + "/{complaintId}/assignment", 200,
                                     params=cpq, body={"revision": ack["revision"], "employeeUserId": employee})
            worker2.call("Nicht zugeordneter Mitarbeiter sieht keinen Verlauf", "GET", complaints + "/{complaintId}/history", 404, params=cpq)
            work, _ = worker.call("Mitarbeiter bearbeitet Reklamation", "PUT", status, 200, params=cpq, body={"revision": assigned["revision"], "status": 2})
            resolved, _ = worker.call("Mitarbeiter löst Reklamation", "PUT", status, 200, params=cpq,
                                      body={"revision": work["revision"], "status": 3, "note": "Nachgereinigt"})
            customer.call("Kunde schließt Reklamation", "PUT", status, 200, params=cpq,
                          body={"revision": resolved["revision"], "status": 4})
            repeated, _ = customer.call("Wiederholte Reklamation löst Besuch aus", "POST", complaints, 201, params=pc, body=complaint)
            assert repeated["requiresVisit"]
            admin.call("Kontrollbesuch dokumentieren", "PUT", complaints + "/{complaintId}/visit", 200, params=dict(pc, complaintId=repeated["id"]),
                       body={"revision": repeated["revision"], "note": "Vor Ort kontrolliert"})
            customer.call("Reklamationsverlauf anzeigen", "GET", complaints + "/{complaintId}/history", 200, params=cpq, capture="12-reklamationsverlauf.png")
            inspections = scoped + "/office-inspections"
            inspection_body = {"items": [{"area": i, "condition": 0, "observation": "Geprüft"} for i in range(6)]}
            customer.call("Kunde darf keine Büroprüfung erfassen", "POST", inspections, 403, params=pc, body=inspection_body)
            inspection, _ = admin.call("Monatliche Büroprüfung erfassen", "POST", inspections, 201, params=pc, body=inspection_body)
            assert len(inspection["items"]) == 6
            ip = dict(pc, inspectionId=inspection["id"])
            photo = inspections + "/{inspectionId}/items/{itemId}/photo"
            pp = dict(ip, itemId=inspection["items"][0]["id"])
            admin.call("Falsches Dateiformat ablehnen", "POST", photo, 400, params=pp, body={"base64Image": "not-an-image"})
            admin.call("Privates Foto neu kodieren und speichern", "POST", photo, 201, params=pp,
                       body={"base64Image": base64.b64encode(synthetic_png()).decode()})
            outsider.call("Fremdes Foto bleibt privat", "GET", photo, 404, params=pp)
            _, headers = customer.call("Berechtigter Kunde sieht JPEG", "GET", photo, 200, params=pp)
            assert headers["content-type"].startswith("image/jpeg")
            result, _ = customer.call("Büroprüfung mit sechs Bereichen", "GET", inspections + "/{inspectionId}", 200, params=ip, capture="14-buero-pruefung.png")
            assert result["items"][0]["hasPhoto"]
            # CC-15–17: archived report, email preference, approval-only notification privacy.
            report_root = "/api/cleancheck/companies/{companyId}/monthly-reports"
            preference = "/api/cleancheck/companies/{companyId}/report-email-preference"
            notifications = "/api/cleancheck/me/notifications"
            pref, _ = customer.call("Monatsbericht bleibt standardmäßig im Programm", "GET", preference, 200, params=ca)
            assert pref["emailEnabled"] is False
            customer.call("E-Mail-Berichte freiwillig aktivieren", "PUT", preference, 200, params=ca, body={"emailEnabled": True})
            customer.call("E-Mail-Berichte wieder abwählen", "PUT", preference, 200, params=ca, body={"emailEnabled": False})
            report_input = {"month": previous_month.isoformat()}
            customer.call("Kunde darf keine Berichte archivieren", "POST", scoped + "/monthly-reports", 403, params=pc, body=report_input)
            admin.call("Pflichtbewertung am zweiten Standort fehlt", "POST", scoped + "/monthly-reports", 409, params=pd, body=report_input)
            report, _ = admin.call("Monatsbericht archivieren", "POST", scoped + "/monthly-reports", 201, params=pc, body=report_input)
            rp = dict(ca, reportId=report["id"])
            admin.call("Doppelte Archivierung ablehnen", "POST", scoped + "/monthly-reports", 409, params=pc, body=report_input)
            report_page, _ = customer.call("Kunde sieht archivierten Bericht", "GET", report_root, 200, params=ca)
            assert report_page["totalCount"] == 1
            detail, _ = customer.call("Monatsbericht mit Bewertung ohne Finanzdetails", "GET", report_root+"/{reportId}", 200, params=rp, capture="15-monatsbericht.png")
            assert detail["report"]["stars"] == 2 and "profit" not in detail["report"]
            _, pdf_headers = customer.call("Archiviertes PDF herunterladen", "GET", report_root+"/{reportId}/pdf", 200, params=rp)
            assert pdf_headers["content-type"].startswith("application/pdf")
            outsider.call("Fremder Kunde darf PDF nicht lesen", "GET", report_root+"/{reportId}/pdf", 404, params=rp)
            worker.call("Mitarbeiter darf Kundenbericht nicht sehen", "GET", report_root+"/{reportId}", 403, params=rp)
            customer.call("Kunde darf keine Prämie berechnen", "POST", "/api/cleancheck/companies/{companyId}/finances/{financeId}/bonus", 403, params=dict(ca, financeId=2147483647))
            admin.call("Unbekannter Finanzmonat", "POST", "/api/cleancheck/companies/{companyId}/finances/{financeId}/bonus", 404, params=dict(ca, financeId=2147483647))
            bonuses, _ = worker.call("Keine Prämie vor Genehmigung", "GET", "/api/cleancheck/me/bonuses", 200)
            assert bonuses["totalCount"] == 0
            notes, _ = worker.call("Mitarbeiter erhält keine Kundennachrichten", "GET", notifications, 200)
            assert notes["totalCount"] == 0
            notes, _ = customer.call("Kunde sieht eigene Benachrichtigungen", "GET", notifications, 200, capture="17-benachrichtigungen.png")
            assert notes["totalCount"] > 0
            note_id = notes["data"][0]["id"]
            outsider.call("Fremde Nachricht kann nicht gelesen werden", "PUT", notifications+"/{notificationId}/read", 404, params={"notificationId":note_id})
            read, _ = customer.call("Eigene Meldung als gelesen markieren", "PUT", notifications+"/{notificationId}/read", 200, params={"notificationId":note_id})
            assert read["readAtUtc"]
            # CC-18–19: role-specific dashboard and persisted business history.
            dashboard = "/api/cleancheck/me/dashboard"
            history_path = "/api/cleancheck/companies/{companyId}/audit-history"
            summary, _ = admin.call("Administratorübersicht mit Finanzzusammenfassung", "GET", dashboard, 200,
                                    query={"companyId": ca["companyId"]}, capture="18-admin-uebersicht.png")
            assert "finance" in summary and summary["activeContracts"] >= 1
            summary, _ = customer.call("Kundenübersicht mit genau zwei Standorten", "GET", dashboard, 200, capture="19-kunden-uebersicht.png")
            assert summary["totalCount"] == 2 and "finance" not in summary
            assert {x["locationId"] for x in summary["data"]} == {lc, ld}
            summary, _ = worker.call("Mitarbeiterübersicht ohne Finanzen", "GET", dashboard, 200, capture="20-mitarbeiter-uebersicht.png")
            assert "finance" not in summary and lc in {x["locationId"] for x in summary["data"]}
            outsider.call("Fremde Unternehmensübersicht bleibt verborgen", "GET", dashboard, 404, query={"companyId": ca["companyId"]})
            customer.call("Kunde darf Unternehmenshistorie nicht lesen", "GET", history_path, 403, params=ca)
            worker.call("Mitarbeiter darf Unternehmenshistorie nicht lesen", "GET", history_path, 403, params=ca)
            history, _ = admin.call("Dokumentierter Standortverlauf mit Filter", "GET", history_path, 200,
                                    params=ca, query={"locationId": lc, "pageSize": 50}, capture="21-unternehmensverlauf.png")
            history_types = {x["type"] for x in history["data"]}
            assert {"Reinigungsplan genehmigt", "Reinigung abgeschlossen", "Bewertung abgegeben", "Reklamationsereignis", "Büro-Zustandsprüfung", "Monatsbericht archiviert"} <= history_types
            assert all(x["locationId"] == lc for x in history["data"])
            admin.call("Standortzugriff entziehen", "DELETE", LOCATIONS + "/{locationId}/customers/{companyCustomerId}",
                       200, params=dict(pc, companyCustomerId=member))
            outsider.call("Fremde Einwilligung nicht entziehen", "PUT", pub, 404, params=publication_params,
                          body={"publish": False, "revision": publication_revision})
            customer.call("Einwilligung nach Zugriffsentzug zurückziehen", "PUT", pub, 200, params=publication_params,
                          body={"publish": False, "revision": publication_revision})
            visitor = Swagger(browser)
            try:
                hidden, _ = visitor.call("Zurückgezogener Text nicht öffentlich", "GET", reviews, 200)
                assert hidden["totalCount"] == 0
            finally:
                visitor.close()
            customer.call("Entzogener Zugriff wirkt sofort", "GET", daily, 404, params=pc)
            customer.call("Entzogener Bericht bleibt geschützt", "GET", report_root+"/{reportId}/pdf", 404, params=rp)
            summary, _ = customer.call("Übersicht entfernt entzogenen Standort sofort", "GET", dashboard, 200)
            assert summary["totalCount"] == 1 and summary["data"][0]["locationId"] == ld
            page, _ = customer.call("Zweiter Standort bleibt zugänglich", "GET", mine, 200)
            assert page["totalCount"] == 1 and page["data"][0]["locationId"] == ld
        finally:
            for session in (customer, worker, worker2, outsider):
                session.close()

    finally:
        admin.close()

def run_pricing(browser):
    import uuid
    root = "/api/pricing-agent"
    visitor = Swagger(browser)
    try:
        visitor.call("Pricing erfordert Anmeldung", "GET", root+"/profile", 401)
        visitor.login("http-admin@example.invalid")
        visitor.call("Pricing nur SuperAdmin", "GET", root+"/profile", 403)
    finally:
        visitor.close()
    admin = Swagger(browser)
    try:
        admin.login("pricing-superadmin@example.invalid")
        profile, _ = admin.call("Keine vorgegebenen Geschäftspreise", "GET", root+"/profile", 200)
        assert profile["revision"] == 0 and profile["introductionHourlyNet"] is None
        scenario = dict(recordKey=str(uuid.uuid4()),profileRevision=0,title="Fiktives Büro",rateMode="intro",manualHourlyNet=None,
                        scopeKey="office-a",region="gifhorn",service="office",materialsIncluded=True,travelIncluded=True,
                        monthlyTravelCost=20,monthlyEquipmentCost=0,monthlyAdministrationCost=20,monthlyOtherCost=0,inputsConfirmed=True,
                        tasks=[dict(code="base",label="Boden",unit="hour",isExtra=False,quantityPerVisit=2,visitsPerMonth=10,
                                    minutesPerUnit=60,directCostNetPerUnit=1,extraPriceNetPerUnit=None)])
        preview, _ = admin.call("Fehlende Preise bleiben offen", "POST", root+"/calculations/preview", 200, body=scenario)
        assert preview["state"] == "incomplete" and preview["proposedNet"] is None
        today = datetime.now(ZoneInfo("Europe/Berlin")).date().isoformat()
        update = dict(revision=0,grossHourlyWage=15,employerCostPercent=20,productiveTimePercent=90,reservePercent=0,
                      minimumMarginPercent=10,targetMarginPercent=20,introductionHourlyNet=30,standardHourlyNet=35,
                      wageVerifiedOn=today,wageEvidenceReference="test-wage")
        profile, _ = admin.call("Fiktive Preisparameter versionieren", "PUT", root+"/profile", 200, body=update)
        assert profile["revision"] == 1
        admin.call("Veraltete Profilrevision", "PUT", root+"/profile", 409, body=update)
        scenario["profileRevision"] = 1
        preview, _ = admin.call("Monatliche Basis kalkulieren", "POST", root+"/calculations/preview", 200, body=scenario)
        assert preview["state"] == "ready" and preview["totalCostNet"] == 460 and preview["proposedNet"] == 600
        calc, _ = admin.call("Kalkulationsentwurf speichern", "POST", root+"/calculations", 200, body=scenario)
        assert calc["decision"] == "draft"
        repeated, _ = admin.call("Kalkulationskennung idempotent", "POST", root+"/calculations", 200, body=scenario)
        assert repeated["id"] == calc["id"]
        params = {"id":calc["id"]}
        decision, _ = admin.call("Manuelle Freigabe ohne Versand", "PUT", root+"/calculations/{id}/decision", 200,
                                 params=params,body={"decision":"approved","reason":"Manuell geprüft"})
        assert decision["decision"] == "approved"
        offer_ids=[]
        for name, price in (("a",29),("b",32),("c",35)):
            offer=dict(recordKey=str(uuid.uuid4()),companyKey=name,companyName="Fiktiv "+name,region="gifhorn",service="office",scopeKey="office-a",
                       sourceReference="test-quote",observedOn=today,validUntil=None,currency="EUR",basis="hour",amount=price,taxBasis="net",vatPercent=None,
                       monthlyPersonHours=20,monthlyVisits=10,monthlyUnits=100,minimumHoursPerVisit=0,
                       materialsIncluded=True,travelIncluded=True,extraTravelNetPerVisit=None,extraMaterialsNetPerMonth=None,
                       ratingStars=None,ratingCount=None,ratingObservedOn=None,ratingSourceReference=None,extras=[],issues=[])
            saved, _ = admin.call("Fiktives Konkurrenzangebot "+name, "POST", root+"/offers", 200, body=offer)
            offer_ids.append(saved["offer"]["recordKey"])
        compare=dict(region="gifhorn",service="office",scopeKey="office-a",materialsIncluded=True,travelIncluded=True,maxAgeDays=90)
        result, _ = admin.call("Drei vergleichbare Angebote", "POST", root+"/market/compare", 200, body=compare)
        assert result["comparableCompanies"] == 3 and result["medianHourlyNet"] == 32
        result, _ = admin.call("Preisempfehlung ohne Preisänderung", "GET", root+"/calculations/{id}/recommendation", 200, params=params)
        assert result["marketMedianHourlyNet"] == 32 and result["baseHourlyNet"] == 30
        admin.call("Angebot zurückziehen", "PUT", root+"/offers/{id}/withdraw", 204, params={"id":offer_ids[0]})
        result, _ = admin.call("Kein Median bei zu kleiner Stichprobe", "POST", root+"/market/compare", 200, body=compare)
        assert result["comparableCompanies"] == 2 and result["medianHourlyNet"] is None
    finally:
        admin.close()

try:
    with sync_playwright() as playwright:
        channel = os.environ.get("SMARTCLEAN_SWAGGER_BROWSER_CHANNEL")
        browser = playwright.chromium.launch(headless=True, **({"channel": channel} if channel else {}))
        try:
            run(browser)
            run_pricing(browser)
        finally:
            browser.close()
    print(f"PASS: {len(RESULTS)} actual Swagger UI Execute requests; every expected HTTP status and data assertion passed.", flush=True)
finally:
    (OUTPUT / "swagger-manual-results.json").write_text(json.dumps(RESULTS, ensure_ascii=False, indent=2))
