# Persistent product image storage (Task 26)

The storage CI job uses disposable PostgreSQL and Redis containers and synthetic accounts. It publishes the API twice into separate directories and runs each release with the same absolute external `ASPNETCORE_WEBROOT`, under the GitHub runner's temporary directory.

Checks:
- Reject an invalid image without creating a PNG file.
- Upload a generated valid PNG and verify the database photo association, physical location, exact bytes, authenticated static response and anonymous denial.
- Restart from a separate published release; verify the original photo reference and SHA-256 checksum remain unchanged.
- Replace the image and verify old file removal and new bytes.
- Delete the product and verify the product and image no longer exist.

No deployment, real credentials, production files, or external SMTP are used. The workflow retains only pass/fail text; generated images and the state file are temporary.

Before deployment, allocate a durable storage directory/volume outside the replaceable release directory, set `ASPNETCORE_WEBROOT` to its absolute path, grant only the application identity the needed directory permissions, and include it in the coordinated database/file backup and restore plan. Verify available disk space and storage permissions on the actual host. These CI tests demonstrate persistence across releases on one runner, not durability across host loss or multi-instance coordination.
