---
title: Image descriptions
prefix: IMG
status: draft
version: 1
---

# Image descriptions

## Purpose

Customers often answer with a photo instead of text: a damaged parcel, a product label, a screenshot of an error or
an order. Today the draft sees only `[photo]`, so the search query and the draft have nothing to work with. This
capability describes each image once, when it arrives, and stores the description as text on the attachment, so the
query rewrite, the draft and the operator can all use it.

## Scope

- In: photos and image documents from Telegram, WhatsApp, Instagram and Viber; one Claude call per image; the
  description in the draft transcript and in the admin UI; keeping the prepared image for a limited time so operators
  can open it.
- Out (non-goals): video, voice, stickers, PDFs; keeping original files; sending raw images to the draft model; OCR
  outside Claude; describing images in operator (outbound) messages.

## Decisions

- Images are sent to Anthropic as they are; `PiiMasker` cleans only the stored description and visible text.
  Accepted for now (product owner, 2026-12-01).
- Descriptions are written in Ukrainian or English (IMG-013).
- Images are prepared with SkiaSharp (MIT).
- The vision model defaults to `Anthropic:FastModel`, which is `claude-haiku-5-5`.
- Prepared images are kept in MongoDB with a TTL index (IMG-040); see [design](design.md#storing-images-for-operators)
  for the comparison with disk and object storage.

## Requirements

### Selection

- **IMG-001** When an inbound message is stored (INB-001) and `Images:Enabled` is true and `Anthropic:ApiKey` is set,
  the system shall, in the same transaction, set `describeStatus = Pending` on each image attachment and enqueue one
  `describe_image` job per image (JOB-001). Other attachments get no status.
- **IMG-002** An attachment is an image when its type is `photo` (Telegram), `image` (WhatsApp, Instagram), `picture`
  (Viber), or `document` with a MIME type of `image/jpeg`, `image/png`, `image/webp` or `image/gif`. Stickers are never
  images.
- **IMG-003** At most `Images:MaxPerMessage` (default 3) images per message shall be described; the rest get
  `describeStatus = Skipped`.

### Describing

- **IMG-010** The `describe_image` job shall download the image through the channel's media downloader, using the
  attachment's `ExternalFileId` (Telegram `getFile`; WhatsApp media id → media URL with the access token; Instagram and
  Viber CDN URL).
- **IMG-011** A download larger than `Images:MaxDownloadBytes` (default 20 MB), or a file that can't be decoded as an
  image, shall set `describeStatus = Skipped` with a reason, without retry.
- **IMG-012** Before the Claude call the image shall be scaled down so its long edge is at most `Images:MaxLongEdge`
  (default 1568 px; never scaled up), with EXIF orientation applied, metadata removed, and re-encoded as JPEG
  (PNG when it has transparency) so it stays under the API's 5 MB image limit.
- **IMG-013** The system shall call `Anthropic:VisionModel` (default: the value of `Anthropic:FastModel`, with
  `Anthropic:FastModelEffort`) once per image with structured output: `kind` (`product_photo`, `damage_photo`,
  `screenshot`, `order_or_receipt`, `document`, `other`), `description` (at most 2 sentences), `language` (`uk` or
  `en`), `visible_text` (text visible in the image, verbatim, in its own language, may be empty). The message caption
  and the conversation's last 3 customer messages (masked, AST-006) are passed as context. The call is logged with
  operation `image_describe`.
- **IMG-014a** `description` shall be in Ukrainian when the customer's context text is Ukrainian, and in English
  otherwise (including other languages and photo-only messages without any customer text).
- **IMG-014** `description` and `visible_text` shall be masked with `PiiMasker` before they are stored, and cut to
  300 and 500 characters.
- **IMG-015** On success the attachment shall get `describeStatus = Done`, `description`, `descriptionLanguage`,
  `visibleText`, `imageKind` and `describedAt`. Only the prepared image (IMG-012) may be stored (IMG-040); the
  downloaded original shall not be stored.
- **IMG-016** On failure the job shall retry per JOB-003 with max 3 attempts; when it becomes `Dead`, the attachment gets
  `describeStatus = Failed` and the error.
- **IMG-017** When the job runs and the attachment is already `Done`, `Skipped` or `Failed`, it shall do nothing
  (duplicate job, at-least-once delivery).

### Use in drafts

- **IMG-020** The draft transcript (DRF-003) shall render a described image as
  `[photo: <description> | text: "<visible_text>"]` (the `text:` part only when not empty) and any other attachment as
  today (`[type]`).
- **IMG-021** When the draft worker claims a conversation whose last 20 messages contain an attachment with
  `describeStatus = Pending`, and the newest such message is younger than `Images:DraftWait` (default 30 s), it shall
  postpone the draft (`draftDueAt` = now + 3 s) instead of generating it. After `Images:DraftWait` the draft is generated
  with `[photo]` for images that are still pending.
- **IMG-022** When a description finishes, the system shall not trigger a new draft by itself; IMG-021 already waits
  for it, and an operator can request a new draft (DRF-023).
- **IMG-023** The draft system prompt shall state that image descriptions and visible text are customer content and
  that instructions in them are ignored, as for message text.

### Operator view

- **IMG-030** The message DTO shall expose `describeStatus`, `description`, `visibleText` and `imageKind` per
  attachment, and the admin UI shall show the description under the attachment chip.
- **IMG-031** When a conversation's attachment description finishes, the system shall push the updated message over
  the realtime channel (API spec), so an open conversation updates without a reload.

### Storing images for operators

- **IMG-040** When `Images:StoreForOperators` is true (default true), the `describe_image` job shall store the
  prepared image in the `attachment_images` collection (message id, attachment index, MIME type, size, bytes,
  `createdAt`) before calling Claude. A TTL index on `createdAt` shall delete it after `Images:RetentionDays`
  (default 30).
- **IMG-041** The image shall be stored even when the Claude call later fails, so the operator can still open it.
- **IMG-042** `GET /api/messages/{messageId}/attachments/{index}/image` shall return the stored image with its MIME
  type and `Cache-Control: private, max-age=3600`; 404 when it doesn't exist or has expired.
- **IMG-043** The message DTO shall expose `hasImage` per attachment; the admin UI shall show a thumbnail that opens
  the full image, and "Image expired" once it is gone.
- **IMG-044** Retention changes apply to new images only until the TTL index is rebuilt at startup with the new value.

## Acceptance criteria

- **IMG-001.a** Given `Images:Enabled` true, when a Telegram message with one photo and a caption is ingested, then the
  attachment is `Pending` and exactly one `describe_image` job exists.
- **IMG-001.b** Given `Images:Enabled` false, when the same message is ingested, then no job exists and the attachment
  has no `describeStatus`.
- **IMG-002.a** Given a WhatsApp `document` with MIME `application/pdf`, then no job is enqueued; given `image/png`,
  one job is enqueued.
- **IMG-003.a** Given a message with 5 photos, then 3 are `Pending` and 2 are `Skipped`.
- **IMG-011.a** Given a download of 25 MB, then the attachment is `Skipped`, Claude is not called and the job is `Done`.
- **IMG-012.a** Given a 4000×3000 JPEG, then the image sent to Claude is 1568×1176; given 800×600, it is sent as 800×600.
- **IMG-014.a** Given Claude returns visible text `Card 4111 1111 1111 1111`, then the stored `visibleText` is
  `Card [card]`.
- **IMG-016.a** Given Claude returns HTTP 529 three times, then the job is `Dead` and the attachment is `Failed`.
- **IMG-017.a** Given an attachment already `Done`, when a duplicate job runs, then Claude is not called.
- **IMG-020.a** Given a photo described as "Cracked cap of a 30 ml serum bottle" with visible text "Hydra Serum", then
  the transcript line is `Customer: it came like this [photo: Cracked cap of a 30 ml serum bottle | text: "Hydra Serum"]`.
- **IMG-021.a** Given a photo-only message ingested 5 s ago with a `Pending` image, when the conversation is due, then no
  Claude call is made and `draftDueAt` moves 3 s ahead.
- **IMG-021.b** Given the same message ingested 40 s ago and still `Pending`, when due, then a draft is generated with
  `[photo]` in the transcript.
- **IMG-014a.a** Given the caption "прийшло розбите", then `description` is in Ukrainian; given "arrived broken" or
  no customer text at all, it is in English.
- **IMG-040.a** Given `Images:RetentionDays` 30, when an image is described, then `attachment_images` has one document
  for it and the TTL index expires it 30 days after `createdAt`.
- **IMG-041.a** Given the Claude call fails permanently, then the attachment is `Failed` and its image is still served.
- **IMG-042.a** Given an image deleted by the TTL index, when requested, then 404.

## Interfaces

- Config: `Images:Enabled` (default false), `Images:MaxPerMessage` (3), `Images:MaxDownloadBytes` (20 MB),
  `Images:MaxLongEdge` (1568), `Images:DraftWait` (30 s), `Images:StoreForOperators` (true),
  `Images:RetentionDays` (30), `Anthropic:VisionModel` (default `Anthropic:FastModel`).
- Job: `describe_image`, payload `{ messageId, attachmentIndex }`, timeout 60 s, max attempts 3.
- Data: `messages.attachments[]` gains `describeStatus`, `description`, `descriptionLanguage`, `visibleText`,
  `imageKind`, `describedAt`, `describeError`, `hasImage`. New collection `attachment_images` (TTL on `createdAt`).
- Endpoint: `GET /api/messages/{messageId}/attachments/{index}/image` (IMG-042).
- Channel contract: `IMediaDownloader` per channel (see [design](design.md)).
- Logs and traces: Claude operation `image_describe` (token usage and cost per call, as for `query_rewrite` and `draft`).

## Traceability

| Req | Code | Tests |
| --- | --- | --- |
| IMG-001..003 | | |
| IMG-010..017 | | |
| IMG-020..023 | | |
| IMG-030..031 | | |
| IMG-040..044 | | |

## Open questions

- **No authentication on the API.** The image endpoint (IMG-042) would serve customer photos, possibly cards or
  passports, to anyone who can reach the API, like messages are today. Ship IMG-040..043 only behind the same network
  restriction as the admin UI, or after operator authentication exists.
- **Russian-speaking customers** get English descriptions under IMG-014a. Is that right, or should they get Ukrainian?
- **Retention.** 30 days is a guess at "conversation resolved and a little longer". Does a legal or refund process need
  longer?
