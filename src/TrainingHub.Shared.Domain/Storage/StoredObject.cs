namespace TrainingHub.Shared.Domain.Storage;

/// <summary>
/// The bytes an object store holds under one key, and what they are.
/// </summary>
/// <param name="Content">The bytes.</param>
/// <param name="ContentType">The media type they were stored with.</param>
/// <remarks>
/// Buffered rather than streamed. Everything this store holds is bounded — a portrait is capped at
/// a few mebibytes — so handing back an array keeps callers, tests and the HTTP layer free of
/// stream lifetimes that would buy nothing at this size.
/// <para>
/// It sits with the base classes, apart from the <c>IObjectStore</c> port that answers with it,
/// because a domain port answers with it too: <c>ITrainerPhotoStore</c> hands a portrait back to
/// the aggregate's callers in this shape, and a domain names nothing above itself (ADR 0108).
/// </para>
/// </remarks>
public sealed record StoredObject(ReadOnlyMemory<byte> Content, string ContentType);
