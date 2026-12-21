using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

public sealed partial class AdminRequestsViewModel
{
    // One non-retryable POST. Refresh on a conflict or lost response as well, since the decision may have landed.
    public async Task ApplyAsync(AdminRequestRow row, AdminRequestAction action, string? reason = null)
    {
        if (!CanAct || !row.Allows(action) || !Rows.Contains(row) || _actor is not { } actor || _visit is null)
        {
            return;
        }
        var token = _visit.Token;
        IsSaving = true;
        Notice = "";
        try
        {
            bool success;
            try
            {
                var response = await requests.ApplyAsync(actor, row.Id, action, reason, token);
                success = response.Id == row.Id;
            }
            catch (Exception ex) when (token.IsCancellationRequested || AdminFailures.IsExpected(ex))
            {
                if (!OnPage(token))
                {
                    return;
                }
                if (Refused(ex))
                {
                    Unavailable(LibraryErrors.Denied);
                    return;
                }
                success = false;
            }
            if (!OnPage(token))
            {
                return;
            }
            NoticeIsError = !success;
            Notice = AppText.Get((action, success) switch
            {
                (AdminRequestAction.Approve, true) => "web.admin.requests.toast.approved",
                (AdminRequestAction.Decline, true) => "web.admin.requests.toast.declined",
                (AdminRequestAction.Cancel, true) => "web.admin.requests.toast.cancelled",
                (AdminRequestAction.Retry, true) => "web.admin.requests.toast.retried",
                (AdminRequestAction.Approve, false) => "web.admin.requests.toast.approveFailed",
                (AdminRequestAction.Decline, false) => "web.admin.requests.toast.declineFailed",
                (AdminRequestAction.Cancel, false) => "web.admin.requests.toast.cancelFailed",
                _ => "web.admin.requests.toast.retryFailed",
            });
            await ReadAsync(refresh: true, afterWrite: true);
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsSaving = false;
            }
        }
    }

    public async Task<IReadOnlyList<AdminRequestHistoryRow>?> EventsAsync(AdminRequestRow row)
    {
        if (!CanAct || !Rows.Contains(row) || _actor is not { } actor || _read is null)
        {
            return null;
        }
        var token = _read.Token;
        try
        {
            var events = await requests.EventsAsync(actor, row.Id, token);
            return OnPage(token) && Rows.Contains(row) ?
                [.. (events.Items ?? []).Select(e => AdminRequestHistoryRow.Of(e, time.LocalTimeZone))] : null;
        }
        catch (Exception ex) when (token.IsCancellationRequested || AdminFailures.IsExpected(ex))
        {
            if (OnPage(token) && Refused(ex))
            {
                Unavailable(LibraryErrors.Denied);
            }
            return null;
        }
    }
}
