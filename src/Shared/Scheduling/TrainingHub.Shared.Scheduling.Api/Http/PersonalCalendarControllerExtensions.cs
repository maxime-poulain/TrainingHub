using Microsoft.AspNetCore.Mvc;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;

namespace TrainingHub.Shared.Scheduling.Api.Http;

/// <summary>The HTTP shape of an exported calendar, written once for both hosts.</summary>
public static class PersonalCalendarControllerExtensions
{
    /// <summary>Answers the calendar file to download, or 204 when there is no commitment to write.</summary>
    /// <remarks>
    /// 204 rather than an empty file: a calendar must hold at least one component (RFC 5545, section
    /// 3.6), and some clients report a file without any as damaged.
    /// </remarks>
    /// <param name="controller">The controller answering.</param>
    /// <param name="export">What the member holds and what they no longer do.</param>
    /// <param name="file">The writer of the file.</param>
    /// <returns>The file, or no content.</returns>
    public static ActionResult CommitmentsFile(
        this ControllerBase controller, PersonalCalendarExportDto export, CommitmentCalendarFile file)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(export);
        ArgumentNullException.ThrowIfNull(file);

        if (export.Commitments.Count == 0)
        {
            return controller.NoContent();
        }

        return controller.File(file.Write(export), $"{CommitmentCalendarFile.ContentType}; charset=utf-8", CommitmentCalendarFile.FileName);
    }
}
