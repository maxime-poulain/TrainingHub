# 0104 — Describe a served image as a file

- **Status:** Accepted
- **Amends:** [0006](0006-describe-the-api-with-the-frameworks-openapi-generator.md)
- **Date:** 2026-12-08

**What this changes in 0006.** That record chose the framework's own OpenAPI generator and left the
document's details to transformers written beside it. One detail was settled in comments rather
than in a record, and it was wrong: the three endpoints that serve an image declared their body as
`byte[]`, on the stated belief that the generator renders it as a binary body. It renders it as a
base64 string. This record declares the bodies as files, adds the transformer that keeps the
document language-neutral, and regenerates the client.

## Context

`GET /Trainer/{id}/photo`, `GET /Catalog/trainings/{trainingId}/photo/{photoId}` and
`GET /Catalog/trainers/{trainerId}/photo/{photoId}` answer an image's raw bytes as `image/png`,
`image/jpeg` or `image/webp`. In both hosts the trainer's photo action carried this comment, and
the two catalog actions pointed back to it:

> byte[], which the document generator renders as `type: string, format: binary` — the schema for
> "this response is a file". Naming a FileResult here instead described the body as a JSON object
> with that name, and the generated client dutifully offered to deserialize a portrait.

The second sentence was true on .NET 10. The first was never checked. The document says
`{ "type": "string", "format": "byte" }` — base64, the encoding for bytes carried *inside* JSON — and
the generated client's `GetPhotoAsync` returned `Task<byte[]>` by reading the response through its
JSON deserializer. Nothing calls those three methods today: the front end shows portraits with
`<img>` through the BFF. So the document had been lying about every image the API serves, and the
only reason no one noticed is that no one had used it.

.NET 11 changed the other half. Declared as `FileContentResult`, a response is now described as
`{ "type": "string", "format": "binary" }`, which is what a file is, and NSwag generates a method
returning `FileResponse`, a stream with its headers. One wrinkle: the schema arrives as a component
named `FileContentResult`, referenced from each image, which is the response-side twin of the
`IFormFile` component `UploadedFileTransformer` already removes from uploads.

## Decision

**The three image endpoints declare `FileContentResult`, in both hosts, and a document transformer
inlines its schema and drops the component.**

- **`[ProducesResponseType(typeof(FileContentResult), 200)]`** on the six actions, with the comment
  above each rewritten to say what the document now does and why.
- **`ServedFileTransformer`**, beside `UploadedFileTransformer` in `OpenApiExtensions`: every
  response content that references `FileContentResult` gets the inline binary schema, and the
  component leaves the document, which names no ASP.NET Core class.
- **The client is regenerated** by `scripts/generate-clients.sh`. The three methods return
  `FileResponse`; nothing else in it moves.
- **A rule pins the actions**: `EveryActionThatServesAnImage_DeclaresAFile` reads every action in
  both hosts whose `[Produces]` names an `image/` type and fails unless its success is declared as
  `FileContentResult` — the actions being where the next image endpoint will be written.
- **A shared fact pins the document**: `Document_DescribesAServedPortrait_AsABinaryFile`, in the
  TestKit, so both hosts answer it over HTTP for each of the three addresses — every media type
  inline, `string`/`binary`, and no `FileContentResult` component. The transformer has unit tests
  of its own beside its sibling's.

## Consequences

- **A client generated from this document can read a portrait.** It could not before, and a client
  written in another language from the same document would have tried to decode base64 out of a
  JPEG.
- **The generated signatures change**, from `Task<byte[]>` to `Task<FileResponse>`, which is
  disposable and carries the content type. Nothing in this repository calls them.
- **Two transformers now do the same thing at the two ends of a request.** Kept separate because
  each names the one framework type it removes and is tested against the shape it meets; merged,
  each test would describe half of a class.

## Alternatives considered

**Keep `byte[]` and fix the schema in a transformer.** It would rewrite `format: byte` to
`format: binary` on the image media types, which is to correct the generator's honest description
of `byte[]` instead of declaring the response for what it is.

**Leave it.** Nothing calls the three client methods. A document is a contract with callers this
repository does not know about, and a contract that is wrong for every image the API serves is
wrong whether or not anyone has noticed yet.

## Verification

- **The emitted document**, read after regeneration: the three paths describe each image media type
  as an inline `string`/`binary` schema, and the component list holds no `FileContentResult`.
- **`Document_DescribesAServedPortrait_AsABinaryFile`, watched failing** with the CQRS host's
  photo action back on `byte[]` and the transformer unregistered: it found the reference and the
  `byte` format.
- **`EveryActionThatServesAnImage_DeclaresAFile`, watched failing** with one catalog action back on
  `byte[]`: it named the host, the controller and the action.
- **The regenerated client**, compiled, with the three methods returning `FileResponse`.
- **Both integration suites**, whose photo facts read the served bytes over HTTP and are unchanged.
