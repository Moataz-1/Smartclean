"""Verify uploaded images across two published API processes, using CI-only fixtures."""
import hashlib
import json
import os
from pathlib import Path
import re
import struct
import sys
import urllib.error
import urllib.parse
import urllib.request
import zlib

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "http"))
from http_regression import BASE, CATEGORY, PRODUCT, Client


def require(condition, message):
    if not condition:
        raise AssertionError(message)


def png(rgb):
    def chunk(name, data):
        return (struct.pack(">I", len(data)) + name + data
                + struct.pack(">I", zlib.crc32(name + data) & 0xFFFFFFFF))
    return (b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">IIBBBBB", 1, 1, 8, 2, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(b"\x00" + bytes(rgb)))
            + chunk(b"IEND", b""))


def send_image(client, method, route, fields, contents):
    boundary = "smartclean-storage-fixture"
    body = b"".join(
        (f'--{boundary}\r\nContent-Disposition: form-data; name="{key}"\r\n\r\n'
         f'{value}\r\n').encode() for key, value in fields.items())
    body += (f'--{boundary}\r\nContent-Disposition: form-data; name="Photo"; '
             f'filename="fixture.png"\r\nContent-Type: image/png\r\n\r\n').encode()
    body += contents + f"\r\n--{boundary}--\r\n".encode()
    req = urllib.request.Request(BASE + route, data=body, method=method, headers={
        "Accept": "application/json",
        "Content-Type": "multipart/form-data; boundary=" + boundary,
        "X-CSRF-TOKEN": client.csrf,
    })
    try:
        response = client.opener.open(req, timeout=15)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        response.read()
        return response.status, response.headers


def get_product(client, product_id):
    code, body, _ = client.send("GET", PRODUCT + "get-by-id/" + str(product_id))
    require(code == 200 and body["id"] == product_id, "Product read failed")
    require(len(body["photos"]) == 1, "Expected exactly one photo")
    require(body["photos"][0]["productId"] == product_id, "Wrong photo association")
    return body


def check_path(relative, root):
    require(re.fullmatch(r"Image/Products/[0-9a-f]{32}\.png", relative),
            "Unexpected stored image path")
    path = (root / relative).resolve()
    require(path.is_relative_to(root), "Image is outside the configured webroot")
    return path


def get_image(client, relative):
    request = urllib.request.Request(BASE + "/" + urllib.parse.quote(relative, safe="/"))
    try:
        response = client.opener.open(request, timeout=15)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        return response.status, response.read(), response.headers


def check_image(client, relative, expected, root, release):
    path = check_path(relative, root)
    require(path.is_file() and path.read_bytes() == expected, "Image missing or bytes changed")
    require(not (release / "wwwroot" / relative).exists(), "Image unexpectedly stored with binaries")
    code, content, headers = get_image(client, relative)
    require(code == 200 and content == expected, "Authenticated static image read failed")
    require(headers.get_content_type() == "image/png", "Wrong image Content-Type")
    require("no-store" in headers.get("Cache-Control", ""), "Missing private cache policy")
    require(get_image(Client(), relative)[0] == 401, "Anonymous access unexpectedly allowed")


def main():
    require(os.environ.get("GITHUB_ACTIONS") == "true", "CI-only test")
    runner = Path(os.environ["RUNNER_TEMP"]).resolve()
    root = Path(os.environ["ASPNETCORE_WEBROOT"]).resolve()
    mode, state_arg, release_arg = sys.argv[1:]
    state, release = Path(state_arg).resolve(), Path(release_arg).resolve()
    require(all(p != runner and p.is_relative_to(runner) for p in (root, state, release)),
            "Test paths must be within runner temp")
    require(not root.is_relative_to(release) and not release.is_relative_to(root),
            "Webroot and release must be separate")
    require(root.is_dir() and (release / "Smartclean.API.dll").is_file(), "Missing fixture paths")
    admin = Client()
    require(admin.login("http-admin@example.invalid")[0] == 200, "Fixture admin login failed")
    first = png((15, 60, 120))
    second = png((210, 100, 25))
    fields = {"Name": "Storage fixture product", "Description": "CI-only",
              "NewPrice": "12.34"}
    if mode == "create":
        code, categories, _ = admin.send("GET", CATEGORY + "get-all")
        require(code == 200 and categories, "Missing categories")
        fields["CategoryId"] = categories[0]["id"]
        before = set(root.rglob("*.png"))
        code, _ = send_image(admin, "POST", PRODUCT + "add-product", fields, b"not a PNG")
        require(code == 400 and set(root.rglob("*.png")) == before,
                "Invalid upload created a file or was accepted")
        print("PASS: invalid image rejected without writing a file")
        code, headers = send_image(admin, "POST", PRODUCT + "add-product", fields, first)
        require(code == 201 and headers.get("Location"), "Valid image upload failed")
        location = urllib.parse.urlsplit(headers["Location"])
        require(location.netloc in ("", "localhost:7252"), "Unexpected product location")
        match = re.fullmatch(r"/api/Products/get-by-id/(\d+)", location.path, re.IGNORECASE)
        require(match, "Unexpected product route")
        product_id = int(match.group(1))
        product = get_product(admin, product_id)
        relative = product["photos"][0]["imageName"]
        check_image(admin, relative, first, root, release)
        require(set(root.rglob("*.png")) - before == {root / relative}, "Unexpected image files")
        state.write_text(json.dumps({"product_id": product_id, "category_id": fields["CategoryId"],
                                     "path": relative, "sha256": hashlib.sha256(first).hexdigest(),
                                     "first_release": str(release)}))
        print("PASS: uploaded image stored outside published files and served only with authentication")
    elif mode == "verify":
        saved = json.loads(state.read_text())
        require(release != Path(saved["first_release"]), "Expected a distinct published release")
        product_id = saved["product_id"]
        fields.update(CategoryId=saved["category_id"], id=product_id)
        product = get_product(admin, product_id)
        relative = product["photos"][0]["imageName"]
        require(relative == saved["path"], "Photo reference changed after redeployment")
        check_image(admin, relative, first, root, release)
        require(hashlib.sha256((root / relative).read_bytes()).hexdigest() == saved["sha256"],
                "Image checksum changed")
        print("PASS: fresh Release process with same persistent webroot retained the DB reference and exact image bytes")
        code, _ = send_image(admin, "PUT", PRODUCT + "update-product", fields, second)
        require(code == 200, "Image replacement failed")
        replacement = get_product(admin, product_id)["photos"][0]["imageName"]
        require(replacement != relative and not (root / relative).exists(),
                "Previous image was not removed")
        require(get_image(admin, relative)[0] == 404, "Old image is still served")
        check_image(admin, replacement, second, root, release)
        print("PASS: replacing image removes old file and serves the new bytes")
        code, _, _ = admin.send("DELETE", PRODUCT + "delete-product/" + str(product_id))
        require(code == 200, "Product deletion failed")
        require(admin.send("GET", PRODUCT + "get-by-id/" + str(product_id))[0] == 404,
                "Deleted product still exists")
        require(not (root / replacement).exists() and get_image(admin, replacement)[0] == 404,
                "Deleted product image still exists")
        print("PASS: product deletion removes its image and database reference")
    else:
        raise SystemExit("Expected create or verify")


if __name__ == "__main__":
    main()
