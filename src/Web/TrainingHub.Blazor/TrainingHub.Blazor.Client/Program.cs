using TrainingHub.Blazor.Client.Extensions;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using MudBlazor.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.Services.AddMudServices();

builder.Services.AddDependencies();

var host = builder.Build();

// No culture is resolved here, and the absence is the decision (ADR 0100). The server resolved the
// visitor's language before it rendered this page (ADR 0088), and the framework carries that
// answer across: the page persists the server's culture beside the rest of its component state,
// and RunAsync applies it before the satellite assemblies load and before the first component
// renders. Reading <html lang> back through interop, as this boot did on .NET 10, was a second
// channel for the same fact.
await host.RunAsync();
