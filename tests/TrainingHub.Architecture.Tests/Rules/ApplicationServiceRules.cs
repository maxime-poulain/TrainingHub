using System.Reflection;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Common.Results;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What the layered stack's services owe their readers: a name that says the layer, and a use case
/// that either changes state or answers a value.
/// </summary>
/// <remarks>
/// The naming vocabulary spells the layer into every service's name: <c>*DomainService</c> in the
/// domain (ADR 0036, held by <c>EveryDomainService_ExistsByRecord</c>), <c>*CommandHandler</c> and
/// <c>*QueryHandler</c> in the CQRS stack, adapters named after their technology in the
/// infrastructure. This rule holds the layered stack's corner of that vocabulary — until it, the
/// <c>ApplicationService</c> suffix was a convention of fact that a <c>TrainerService</c> could
/// quietly dilute.
/// </remarks>
public sealed class ApplicationServiceRules
{
    /// <summary>
    /// The layered application, names its services in full.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#use-cases",
        "a layered service carries the ApplicationService suffix in full, so the name says the layer " +
        "— the mirror of the domain's *DomainService (ADR 0036)")]
    public void TheLayeredApplication_NamesItsServicesInFull() =>
        Solution.LayeredApplications.DeclaredTypes()
            .Where(type => type.Name.EndsWith("Service", StringComparison.Ordinal))
            .Selected("layered application service")
            .Where(service => !service.Name.EndsWith("ApplicationService", StringComparison.Ordinal))
            .Select(service =>
                $"{service.Name} does not end in ApplicationService. The suffix is the convention " +
                "that tells a reader, at the name alone, which layer they are in — the same bargain " +
                "*DomainService strikes for the domain (ADR 0036)")
            .ShouldHold();

    /// <summary>
    /// Every layered service signature, says which boundary it is on.
    /// </summary>
    /// <remarks>
    /// Two vocabularies meet at the layered stack's application services, and they look alike enough
    /// to be swapped by anybody reading quickly: `EditTrainerHttpRequest` is what a client sends,
    /// `TrainerEditionRequest` is what the application layer accepts after the mapping. The suffix
    /// is what tells them apart at the name alone — a `*Request` in, a `*Dto` out, against
    /// `*HttpRequest` and `*HttpResponse` on the boundary above.
    /// <para>
    /// Since ADR 0048 the two are no longer separable by suffix — `EditTrainerHttpRequest` ends in
    /// `Request` exactly as `TrainerEditionRequest` does — so this rule cannot ask only that. It
    /// excludes the qualified name explicitly, and that clause is the whole guard: without it, an
    /// HTTP contract handed straight to an application service would <em>satisfy</em> the rule
    /// written to catch it.
    /// </para>
    /// <para>
    /// The population is the signatures rather than a folder, because the risk is not a badly named
    /// file: it is an HTTP contract or a domain type appearing where an application model belongs.
    /// A folder scan would miss both. Types the solution does not declare are skipped —
    /// <c>Guid</c>, <c>byte[]</c> and <c>CancellationToken</c> carry no layer to state — and the
    /// wrappers are unwrapped, so <c>Task&lt;Result&lt;TrainerDto&gt;&gt;</c> and
    /// <c>PagedResult&lt;TrainingDto&gt;</c> are read as the payload they carry.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("README#use-cases",
        "the layered application takes a *Request and answers a *Dto, so a name says which boundary " +
        "it belongs to — never confusable with the API's *HttpRequest and *HttpResponse")]
    public void EveryLayeredServiceSignature_SaysWhichBoundaryItIsOn() =>
        Solution.LayeredApplications.DeclaredTypes()
            .Where(type => type.Name.EndsWith("ApplicationService", StringComparison.Ordinal))
            .SelectMany(service => service
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(method => (Service: service, Method: method)))
            .Selected("layered application service method")
            .SelectMany(entry => Ours(entry.Method.GetParameters().Select(parameter => parameter.ParameterType))
                .Where(type => !type.Name.EndsWith("Request", StringComparison.Ordinal)
                               || type.Name.EndsWith("HttpRequest", StringComparison.Ordinal))
                .Select(type => (entry, type, Half: "takes", Suffix: "Request"))
                .Concat(Ours(Unwrap(entry.Method.ReturnType))
                    .Where(type => !type.Name.EndsWith("Dto", StringComparison.Ordinal))
                    .Select(type => (entry, type, Half: "answers", Suffix: "Dto"))))
            .Select(found =>
                $"{found.entry.Service.Name}.{found.entry.Method.Name} {found.Half} " +
                $"{found.type.Name}, which does not end in {found.Suffix}. The layered application " +
                "takes a *Request and answers a *Dto; a name that says neither has to be read to be " +
                "placed, and a name qualified for the transport (*HttpRequest, *HttpResponse) belongs " +
                "to the boundary above rather than here")
            .ShouldHold();

    /// <summary>
    /// The verbs a layered use case that creates something begins with, written out so widening the
    /// set is a visible edit.
    /// </summary>
    /// <remarks>
    /// <c>Create</c> where the domain says create. <c>Enroll</c> and <c>Plan</c> because a member
    /// enrolls and a trainer plans an occurrence: the ubiquitous language has its own word for those
    /// two creations (ADR 0127, ADR 0117), and renaming them <c>Create…</c> would make the code say
    /// what nobody in the business says. A verb added here is a creation the domain names otherwise,
    /// argued where it is added (ADR 0129).
    /// </remarks>
    internal static readonly string[] CreationVerbs = ["Create", "Enroll", "Plan"];

    /// <summary>
    /// Every layered use case, answers what its verb says.
    /// </summary>
    /// <remarks>
    /// Command–query separation without its vocabulary (ADR 0129). The layered stack has no command
    /// and no query, so the rule cannot ask a type what it is; it reads the verb a use case begins
    /// with, and holds what the use case answers to it, both ways:
    /// <list type="bullet">
    /// <item>a creation verb answers <c>Result&lt;Guid&gt;</c>, the identifier of what was created —
    /// Meyer's one exception, which the domain's factories already take;</item>
    /// <item>a retrieval verb answers a value — the verbs ADR 0081 gave the CQRS queries, the same list,
    /// so the two stacks cannot disagree on what a read is;</item>
    /// <item>every other verb answers a bare <c>Result</c>: a change says whether it was made, and the
    /// caller reads back what it became.</item>
    /// </list>
    /// <para>
    /// The verb is the check rather than the payload alone, because the payload is what a change that
    /// handed back its state looked like: <c>Task&lt;Result&lt;TrainingSessionDto&gt;&gt;</c> on
    /// <c>ChangeDeliveryAsync</c> is a well-formed DTO in a well-formed envelope, and only the verb
    /// says it was not a question.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0129",
        "a use case named by a creation verb answers the identifier of what it created, one named by a " +
        "retrieval verb answers a value, and every other use case answers a bare Result")]
    public void EveryLayeredUseCase_AnswersWhatItsVerbSays()
    {
        var useCases = Solution.LayeredApplications.DeclaredTypes()
            .Where(type => type.Name.EndsWith("ApplicationService", StringComparison.Ordinal))
            .SelectMany(service => service
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(method => (Service: service, Method: method, Answered: Answered(method.ReturnType))))
            .Selected("layered use case")
            .ToArray();

        var creations = useCases
            .Where(useCase => BeginsWithOneOf(useCase.Method.Name, CreationVerbs))
            .Where(useCase => useCase.Answered != typeof(Result<Guid>))
            .Select(useCase =>
                $"{useCase.Service.Name}.{useCase.Method.Name} is named as a creation and answers " +
                $"{Spelled(useCase.Answered)}. A creation answers Result<Guid>, the identifier of what it " +
                "created and nothing more: the object itself stays with the use case, as a factory of the " +
                "domain hands it to its caller alone (ADR 0129)");

        var reads = useCases
            .Where(useCase => BeginsWithOneOf(useCase.Method.Name, MessagingRules.RetrievalVerbs))
            .Where(useCase => useCase.Answered == typeof(Result) || useCase.Answered == typeof(void))
            .Select(useCase =>
                $"{useCase.Service.Name}.{useCase.Method.Name} is named as a read and answers " +
                $"{Spelled(useCase.Answered)}, which carries nothing to read. A read answers a value (ADR 0129)");

        var changes = useCases
            .Where(useCase => !BeginsWithOneOf(useCase.Method.Name, CreationVerbs)
                              && !BeginsWithOneOf(useCase.Method.Name, MessagingRules.RetrievalVerbs))
            .Where(useCase => useCase.Answered != typeof(Result))
            .Select(useCase =>
                $"{useCase.Service.Name}.{useCase.Method.Name} answers {Spelled(useCase.Answered)}. A use " +
                "case that changes state answers a bare Result, as a command does, and the caller reads " +
                $"back what changed; a creation begins with {string.Join(", ", CreationVerbs)} and a read " +
                $"with {string.Join(", ", MessagingRules.RetrievalVerbs)} (ADR 0129)");

        creations.Concat(reads).Concat(changes).ShouldHold();
    }

    /// <summary>Whether a method's name begins with one of the given verbs.</summary>
    private static bool BeginsWithOneOf(string name, IEnumerable<string> verbs) =>
        verbs.Any(verb => name.StartsWith(verb, StringComparison.Ordinal));

    /// <summary>
    /// What a method answers once awaited: the task's payload, <see cref="void"/> for a task that
    /// carries none, or the type itself.
    /// </summary>
    private static Type Answered(Type returned) =>
        returned == typeof(Task) || returned == typeof(ValueTask)
            ? typeof(void)
            : returned.IsGenericType && returned.GetGenericTypeDefinition() is var definition
                                     && (definition == typeof(Task<>) || definition == typeof(ValueTask<>))
                ? returned.GetGenericArguments()[0]
                : returned;

    /// <summary>A type as C# spells it, so <c>Result&lt;TrainingSessionDto&gt;</c> rather than <c>Result`1</c>.</summary>
    private static string Spelled(Type type) =>
        type.IsGenericType
            ? $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", type.GetGenericArguments().Select(Spelled))}>"
            : type.Name;

    /// <summary>The types in a sequence that this solution declares, and therefore names.</summary>
    private static IEnumerable<Type> Ours(IEnumerable<Type> types) =>
        types.Where(type => Solution.Backend.Contains(type.Assembly));

    /// <summary>
    /// What a return type carries: <c>Task</c>, <c>Result</c> and <c>PagedResult</c> are envelopes,
    /// and a bare one carries nothing to name.
    /// </summary>
    private static IEnumerable<Type> Unwrap(Type answered) =>
        answered.IsGenericType
            ? answered.GetGenericArguments().SelectMany(Unwrap)
            : IsAnEnvelope(answered) ? [] : [answered];

    private static bool IsAnEnvelope(Type type) =>
        type.Name is "Task" or "ValueTask" or "Result" or "Void";
}
