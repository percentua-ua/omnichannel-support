---
title: Tenant catalog
prefix: TEN
status: implemented
version: 1
---

# Tenant catalog

## Purpose

Each tenant has a display name, a short description and an icon, shown in the admin UI's tenant picker and header
([TEN-061, TEN-062](spec.md)). They live in a shared MongoDB database so they can be edited without a deploy; the
configuration seeds them once. Which tenants exist is still decided by configuration only ([TEN-001](spec.md)).

## Requirements

- **TEN-011** If a tenant's `IconFile` is set and the file (absolute, or relative to the content root) doesn't exist, is empty, isn't UTF-8 text, is larger than 16 KB or doesn't start (after an optional XML declaration and whitespace) with an `<svg` element, or a tenant's optional `Description` is longer than 300 characters, the system shall refuse to start, naming the tenant and the key (reported with the TEN-008 error).
- **TEN-023** `GET /api/tenants` shall return 200 with `TenantDto[]` `{ id, name, description, iconUrl }` for every configured tenant, ordered by id, with `name` and `description` from the tenant's catalog document (the configured `Name` when the document's `name` is blank, `""` when it has no description), `iconUrl = /api/tenants/{id}/icon`, and no other properties.
- **TEN-024** At startup, for every configured tenant that has no document in collection `tenants` of database `supporthub_system`, the system shall insert `{ _id: <tenant id>, name, description, icon, createdAt, updatedAt }` with `name` = `Tenants:<id>:Name`, `description` = `Tenants:<id>:Description` (`""` when not set), `icon` = the content of `Tenants:<id>:IconFile` (or the monogram of TEN-026), and both times = now (UTC).
- **TEN-025** The system shall never overwrite or update an existing catalog document; changes made to it in MongoDB shall be visible in `GET /api/tenants` and the icon endpoint without a restart.
- **TEN-026** When a tenant has no `IconFile`, its seeded icon shall be a monogram SVG of 64 x 64: the uppercase first letters of the first two words of `Name` (one letter for a one-word name) in white on a square with rounded corners whose fill colour is derived only from the tenant id, so the same id always gets the same colour.
- **TEN-027** The system shall serve only tenants configured in `Tenants`: a catalog document for any other id is not listed, its icon is 404, and no route accepts its id.
- **TEN-028** `GET /api/tenants/{id}/icon` shall return 200 with `Content-Type: image/svg+xml`, the document's `icon` as body, `Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'` and `X-Content-Type-Options: nosniff`; when the document's `icon` is empty or larger than 16 KB, the body shall be the tenant's monogram (TEN-026) instead; an id that is not a configured tenant returns 404.

## Acceptance criteria

- **TEN-011.a** Given `Tenants:bags:IconFile` pointing to a missing file, a 17 KB file or a PNG file, then startup fails naming `bags` and `IconFile`; given `samples/bags-shop/icon.svg`, startup succeeds; given a 301-character `Description`, startup fails naming `Description`.
- **TEN-023.a** Given both tenants seeded, then `GET /api/tenants` returns `[{ "id": "bags", "name": "Mira Bags", "description": "Online bag shop: bags for women, men and kids", "iconUrl": "/api/tenants/bags/icon" }, { "id": "perfume", "name": "Aroma Lane", "description": "Online perfume shop", "iconUrl": "/api/tenants/perfume/icon" }]` and no other properties.
- **TEN-024.a** Given an empty `supporthub_system`, when the app starts, then `tenants` holds `perfume` and `bags` with names, descriptions and the SVG content of `samples/perfume-shop/icon.svg` and `samples/bags-shop/icon.svg`.
- **TEN-025.a** Given the `bags` document's `name` changed to "Mira Bags Outlet" in MongoDB, then `GET /api/tenants` returns "Mira Bags Outlet" without a restart, and after a restart the document still says "Mira Bags Outlet".
- **TEN-026.a** Given a tenant `shoes` named "Step Up" without `IconFile`, then its icon is an SVG with the text `SU` and the same fill colour on every start; a tenant named "Shoes" gets `S`.
- **TEN-027.a** Given a catalog document `shoes` and no `Tenants:shoes`, then `GET /api/tenants` doesn't list it and `GET /api/tenants/shoes/icon` and `GET /api/t/shoes/conversations` return 404.
- **TEN-028.a** Given tenant `bags`, then `GET /api/tenants/bags/icon` returns 200, `image/svg+xml`, the CSP above and `nosniff`; given its `icon` set to `""` in MongoDB, the response is the `MB` monogram.

## Interfaces

- Config: `Tenants:<id>:Name` (required, TEN-004), `Tenants:<id>:Description` (optional), `Tenants:<id>:IconFile`
  (optional, SVG). Initial values: `perfume` - `Name = Aroma Lane`, `Description = Online perfume shop`, `IconFile = samples/perfume-shop/icon.svg`;
  `bags` - `Name = Mira Bags`, `Description = Online bag shop: bags for women, men and kids`, `IconFile = samples/bags-shop/icon.svg`.
- Data: database `supporthub_system`, collection `tenants`: `{ _id: string, name: string, description: string, icon: string (SVG markup, ≤ 16 KB), createdAt: date, updatedAt: date }`.
- `GET /api/tenants` → `TenantDto[]`; `GET /api/tenants/{id}/icon` → `image/svg+xml` ([API spec](../api/spec.md)).

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| TEN-011 | `Core/Tenancy/TenantSettings.cs` | `TenantSettingsTests` |
| TEN-023..028 | `DataLayer/Tenancy/TenantCatalog.cs`, `Core/Tenancy/TenantStartup.cs`, `Api/Controllers/TenantsController.cs` | `TenancyTests`, `TenantRoutingTests`, TC-TEN-001, TC-TEN-023 |

## Open questions

- Description limit of 300 characters (TEN-011). Proposed default: keep it.
- Nothing edits the catalog except MongoDB tools for now (no admin endpoint); the future superadmin role may get one. Proposed default: keep it out of scope.
