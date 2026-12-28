"""HTTP regression suite; only the disposable local seeded Smartclean API."""
import http.cookiejar
import json
import os
import ssl
import unittest
import urllib.error
import urllib.parse
import urllib.request

BASE = "https://localhost:7252"
CATEGORY = "/api/Categorys/"
PRODUCT = "/api/Products/"
BASKET = "/api/Basket/"
ACCOUNT = "/api/Account/"
PASSWORD = os.environ.get("SMARTCLEAN_PERF_PASSWORD", "")
EMAIL = os.environ.get("SMARTCLEAN_PERF_EMAIL", "")
if not EMAIL.endswith("@example.invalid") or not PASSWORD:
    raise SystemExit("Synthetic test credentials required.")

class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None

class Client:
    def __init__(self):
        self.jar = http.cookiejar.CookieJar()
        self.opener = urllib.request.build_opener(
            NoRedirect(),
            urllib.request.HTTPSHandler(context=ssl.create_default_context()),
            urllib.request.HTTPCookieProcessor(self.jar))
        self.csrf = None

    def send(self, method, path, body=None, csrf=True, form=False, extra=None):
        if not path.startswith("/") or path.startswith("//"):
            raise ValueError("Only fixed loopback API paths are allowed")
        request_headers = {"Accept": "application/json"}
        if body is not None:
            if form:
                # Multipart text fields only. File upload lifecycle is tested separately.
                boundary = "smartclean-test-boundary-9876"
                data = "".join(
                    f"--{boundary}\r\nContent-Disposition: form-data; name=\"{key}\"\r\n\r\n{value}\r\n"
                    for key, value in body.items()) + f"--{boundary}--\r\n"
                request_headers["Content-Type"] = "multipart/form-data; boundary=" + boundary
                data = data.encode()
            else:
                data = json.dumps(body).encode()
                request_headers["Content-Type"] = "application/json"
        else:
            data = None
        if csrf and self.csrf:
            request_headers["X-CSRF-TOKEN"] = self.csrf
        if extra:
            request_headers.update(extra)
        request = urllib.request.Request(BASE + path, data=data,
                                         method=method, headers=request_headers)
        try:
            response = self.opener.open(request, timeout=15)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            raw = response.read()
            try:
                payload = json.loads(raw)
            except (ValueError, UnicodeDecodeError):
                payload = None
            return response.status, payload, response.headers

    def refresh_csrf(self):
        status, body, _ = self.send("GET", ACCOUNT + "csrf-token")
        if status != 200 or not body or not body.get("csrfToken"):
            raise AssertionError("Could not retrieve CSRF token")
        self.csrf = body["csrfToken"]

    def login(self, email, password=PASSWORD):
        self.refresh_csrf()
        result = self.send("POST", ACCOUNT + "login", {"email": email, "password": password})
        if result[0] == 200:
            self.refresh_csrf()
        return result

class HttpRegression(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.customer = Client()
        cls.second = Client()
        cls.admin = Client()
        for client, address in [(cls.customer, EMAIL), (cls.second, "http-second@example.invalid"),
                                (cls.admin, "http-admin@example.invalid")]:
            status, _, headers = client.login(address)
            if status != 200:
                raise AssertionError(f"Fixture login failed: {status}")
            # Never include the cookie value in logs.
            cookies = headers.get_all("Set-Cookie", [])
            auth = next((value.lower() for value in cookies if value.startswith("__Host-Smartclean.Auth=")), "")
            if not all(flag in auth for flag in ["httponly", "secure", "samesite=strict", "path=/"]):
                raise AssertionError("Auth cookie flags missing")
        status, body, _ = cls.customer.send("GET", PRODUCT + "get-all?Search=Performance&pageSize=10")
        if status != 200 or len(body["data"]) != 10:
            raise AssertionError("Seeded catalog missing")
        cls.product = body["data"][0]
        status, body, _ = cls.admin.send("GET", CATEGORY + "get-all")
        if status != 200:
            raise AssertionError("Seeded categories missing")
        cls.category = next(c for c in body if c["name"] == cls.product["categoryName"])

    def expect(self, client, method, path, code, **kwargs):
        status, body, headers = client.send(method, path, **kwargs)
        self.assertEqual(status, code, f"{method} {path.split('?')[0]}")
        return body, headers

    def test_anonymous_requires_authentication(self):
        for path in [PRODUCT + "get-all", CATEGORY + "get-all", BASKET + "get-basket-item",
                     "/api/UserManagement/pending-users"]:
            with self.subTest(path=path):
                _, headers = self.expect(Client(), "GET", path, 401)
                self.assertIn("no-store", headers.get("Cache-Control", ""))

    def test_authentication_cookie_and_trace_header(self):
        _, headers = self.expect(self.customer, "GET", PRODUCT + "get-all", 200)
        self.assertTrue(headers.get("X-Trace-Id"))
        self.assertEqual(headers.get("X-Content-Type-Options"), "nosniff")

    def test_invalid_credentials_and_unapproved_account(self):
        self.assertEqual(Client().login(EMAIL, "deliberately-wrong-password")[0], 400)
        self.assertEqual(Client().login("http-pending@example.invalid")[0], 400)

    def test_csrf_required_for_login_and_mutation(self):
        anonymous = Client()
        self.expect(anonymous, "POST", ACCOUNT + "login", 400,
                    body={"email": EMAIL, "password": PASSWORD}, csrf=False)
        self.expect(self.customer, "POST", BASKET + "update-basket", 400,
                    body={"items": [{"id": self.product["id"], "quantity": 3}]}, csrf=False)

    def test_customer_denied_admin_routes(self):
        self.expect(self.customer, "GET", "/api/UserManagement/pending-users", 403)
        self.expect(self.customer, "POST", CATEGORY + "add-category", 403,
                    body={"name": "Forbidden", "description": "Fixture"})
        self.expect(self.customer, "DELETE", PRODUCT + "delete-product/2147483647", 403)

    def test_admin_not_customer_or_superadmin(self):
        self.expect(self.admin, "GET", BASKET + "get-basket-item", 403)
        self.expect(self.admin, "DELETE", "/api/UserManagement/delete-user/nonexistent-fixture", 403)
        self.expect(self.admin, "GET", "/api/UserManagement/pending-users", 200)

    def test_catalog_pagination_search_and_sort(self):
        first, _ = self.expect(self.customer, "GET", PRODUCT + "get-all?PageNumber=1&pageSize=100", 200)
        second, _ = self.expect(self.customer, "GET", PRODUCT + "get-all?PageNumber=2&pageSize=10", 200)
        self.assertEqual(len(first["data"]), 10)
        self.assertEqual(first["totalCount"], second["totalCount"])
        self.assertFalse({x["id"] for x in first["data"]} & {x["id"] for x in second["data"]})
        filtered, _ = self.expect(self.customer, "GET", PRODUCT + "get-all?Search=Performance&Sort=PriceAsc&pageSize=10", 200)
        self.assertEqual(filtered["totalCount"], 1000)
        prices = [p["newPrice"] for p in filtered["data"]]
        self.assertEqual(prices, sorted(prices))

    def test_catalog_validation_and_missing_product(self):
        self.expect(self.customer, "GET", PRODUCT + "get-all?Sort=invalid", 400)
        self.expect(self.customer, "GET", PRODUCT + "get-all?CategoryId=0", 400)
        self.expect(self.customer, "GET", PRODUCT + "get-by-id/2147483647", 404)

    def test_basket_customer_isolation_and_server_price(self):
        body, _ = self.expect(self.customer, "POST", BASKET + "update-basket", 200,
                              body={"items": [{"id": self.product["id"], "quantity": 3, "price": 0.01}]})
        self.assertEqual(body["items"][0]["price"], self.product["newPrice"])
        self.assertEqual(body["items"][0]["quantity"], 3)
        second, _ = self.expect(self.second, "GET", BASKET + "get-basket-item", 200)
        self.assertEqual(second["items"], [])
        self.expect(self.second, "POST", BASKET + "update-basket", 200,
                    body={"items": [{"id": self.product["id"], "quantity": 5}]})
        first, _ = self.expect(self.customer, "GET", BASKET + "get-basket-item", 200)
        self.assertEqual(first["items"][0]["quantity"], 3)
        self.expect(self.second, "DELETE", BASKET + "delete-basket-item", 200)
        first, _ = self.expect(self.customer, "GET", BASKET + "get-basket-item", 200)
        self.assertEqual(first["items"][0]["quantity"], 3)

    def test_basket_rejects_bad_items(self):
        for items in [[{"id": self.product["id"], "quantity": 0}],
                      [{"id": self.product["id"], "quantity": 101}],
                      [{"id": self.product["id"], "quantity": 1}] * 2,
                      [{"id": 2147483647, "quantity": 1}]]:
            with self.subTest(items=items):
                self.expect(self.customer, "POST", BASKET + "update-basket", 400, body={"items": items})

    def test_category_crud_and_restrict_delete(self):
        self.expect(self.admin, "DELETE", CATEGORY + "delete-category/" + str(self.category["id"]), 409)
        _, headers = self.expect(self.admin, "POST", CATEGORY + "add-category", 201,
                                 body={"name": "HTTP Test Category", "description": "Fixture category"})
        location = urllib.parse.urlsplit(headers["Location"])
        self.assertIn(location.netloc, ("", "localhost:7252"))
        body, _ = self.expect(self.admin, "GET", location.path, 200)
        item_id = body["id"]
        self.expect(self.admin, "PUT", CATEGORY + "update-category", 200,
                    body={"id": item_id, "name": "HTTP Updated Category", "description": "Fixture category"})
        body, _ = self.expect(self.admin, "GET", location.path, 200)
        self.assertEqual(body["name"], "HTTP Updated Category")
        self.expect(self.admin, "DELETE", CATEGORY + "delete-category/" + str(item_id), 200)
        self.expect(self.admin, "GET", location.path, 404)

    def test_product_crud_validation_and_basket_refresh(self):
        data = {"Name": "HTTP Fixture Product", "Description": "Fixture", "NewPrice": "12.34", "CategoryId": self.category["id"]}
        self.expect(self.admin, "POST", PRODUCT + "add-product", 400,
                    body=dict(data, NewPrice="-1"), form=True)
        self.expect(self.admin, "POST", PRODUCT + "add-product", 400,
                    body=dict(data, CategoryId=2147483647), form=True)
        _, headers = self.expect(self.admin, "POST", PRODUCT + "add-product", 201, body=data, form=True)
        location = urllib.parse.urlsplit(headers["Location"])
        self.assertIn(location.netloc, ("", "localhost:7252"))
        body, _ = self.expect(self.customer, "GET", location.path, 200)
        item_id = body["id"]
        self.assertEqual(body["newPrice"], 12.34)
        self.expect(self.customer, "POST", BASKET + "update-basket", 200,
                    body={"items": [{"id": item_id, "quantity": 1}]})
        self.expect(self.admin, "PUT", PRODUCT + "update-product", 200,
                    body=dict(data, id=item_id, NewPrice="19.99"), form=True)
        body, _ = self.expect(self.customer, "GET", BASKET + "get-basket-item", 200)
        self.assertEqual(body["items"][0]["price"], 19.99)
        self.expect(self.admin, "DELETE", PRODUCT + "delete-product/" + str(item_id), 200)
        self.expect(self.customer, "GET", location.path, 404)
        body, _ = self.expect(self.customer, "GET", BASKET + "get-basket-item", 200)
        self.assertEqual(body["items"], [])


    def test_contract_http_lifecycle_and_validation(self):
        address = {"street": "Test Street", "houseNumber": "10", "zipCode": "38518", "city": "Gifhorn"}
        def create_resource(path, name):
            _, headers = self.expect(self.admin, "POST", path, 201, body=dict(address, name=name))
            location = urllib.parse.urlsplit(headers["Location"])
            self.assertIn(location.netloc, ("", "localhost:7252"))
            payload, _ = self.expect(self.admin, "GET", location.path, 200)
            return payload["id"]

        a = create_resource("/api/companies", "HTTP Contract Company A")
        b = create_resource("/api/companies", "HTTP Contract Company B")
        la = create_resource(f"/api/companies/{a}/locations", "HTTP Location A")
        lb = create_resource(f"/api/companies/{b}/locations", "HTTP Location B")
        base = f"/api/companies/{a}/contracts"
        other = f"/api/companies/{b}/contracts"
        data = {"contractNumber": "HTTP-CONTRACT-A", "startDate": "2027-01-01", "endDate": "2027-12-31"}
        self.expect(Client(), "GET", base, 401)
        self.expect(self.customer, "GET", base, 403)
        self.expect(self.customer, "POST", base, 403, body=data)
        self.expect(self.admin, "POST", base, 400, body=data, csrf=False)
        self.expect(self.admin, "POST", base, 400, body=dict(data, endDate="2026-12-31"))
        self.expect(self.admin, "GET", base + "?pageSize=51", 400)
        self.expect(self.admin, "GET", "/api/companies/2147483647/contracts", 404)
        created, headers = self.expect(self.admin, "POST", base, 201, body=data)
        contract = created["id"]
        path = f"{base}/{contract}"
        self.assertEqual(urllib.parse.urlsplit(headers["Location"]).path, path)
        detail, _ = self.expect(self.admin, "GET", path, 200)
        self.assertEqual(detail["contractNumber"], data["contractNumber"])
        self.assertEqual(detail["currency"], "EUR")
        self.assertIn(detail["status"], (0, "Draft", "draft"))
        self.expect(self.admin, "GET", f"{other}/{contract}", 404)
        self.expect(self.admin, "PUT", f"{other}/{contract}", 404, body=data)
        self.expect(self.admin, "POST", other, 409, body=data)
        page, _ = self.expect(self.admin, "GET", base + "?pageSize=1&search=HTTP-CONTRACT", 200)
        self.assertEqual(page["totalCount"], 1)
        self.assertEqual(page["data"][0]["id"], contract)
        new_data = dict(data, contractNumber="HTTP-CONTRACT-UPDATED")
        self.expect(self.admin, "PUT", path, 200, body=new_data)
        self.expect(self.admin, "PUT", path + "/status", 409, body={"status": 1})
        self.expect(self.admin, "PUT", path + "/status", 400, body={"status": 99})
        link_data = {"locationId": la, "agreedMonthlyRevenue": 500.50, "startDate": "2027-01-01", "endDate": "2027-12-31"}
        links = path + "/locations"
        self.expect(self.admin, "POST", links, 404, body=dict(link_data, locationId=lb))
        self.expect(self.admin, "POST", links, 400, body=dict(link_data, agreedMonthlyRevenue=-1))
        self.expect(self.admin, "POST", links, 400, body=dict(link_data, startDate="2026-12-01"))
        linked, _ = self.expect(self.admin, "POST", links, 201, body=link_data)
        link_path = links + "/" + str(linked["id"])
        self.expect(self.admin, "POST", links, 409, body=link_data)
        page, _ = self.expect(self.admin, "GET", links, 200)
        self.assertEqual(page["totalCount"], 1)
        self.assertEqual(page["data"][0]["locationId"], la)
        self.expect(self.admin, "PUT", link_path, 200, body=dict(link_data, agreedMonthlyRevenue=650.25))
        page, _ = self.expect(self.admin, "GET", links, 200)
        self.assertEqual(page["data"][0]["agreedMonthlyRevenue"], 650.25)
        self.expect(self.admin, "DELETE", link_path, 200)
        page, _ = self.expect(self.admin, "GET", links, 200)
        self.assertEqual(page["totalCount"], 0)
        self.expect(self.admin, "GET", f"/api/companies/{a}/locations/{la}", 200)
        linked, _ = self.expect(self.admin, "POST", links, 201, body=link_data)
        self.expect(self.admin, "PUT", path + "/status", 200, body={"status": 1})
        self.expect(self.admin, "DELETE", links + "/" + str(linked["id"]), 409)
        self.expect(self.admin, "PUT", path + "/status", 200, body={"status": 3})
        self.expect(self.admin, "PUT", path + "/status", 409, body={"status": 1})
        self.expect(self.admin, "PUT", path, 409, body=data)

    def test_z_logout_revokes_session(self):
        self.expect(self.customer, "POST", ACCOUNT + "logout", 200)
        self.expect(self.customer, "GET", PRODUCT + "get-all", 401)

if __name__ == "__main__":
    unittest.main(verbosity=2)
