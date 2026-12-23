using System.Net.Mail;
using System.Text.Json;

internal sealed partial class Viewer
{
    private static dynamic GoldOutlook()
    {
        var type = Type.GetTypeFromProgID("Outlook.Application")
            ?? throw new InvalidOperationException("従来版Outlookが必要です。");
        return Activator.CreateInstance(type)
            ?? throw new InvalidOperationException("従来版Outlookを起動できませんでした。");
    }

    private static List<(string Address, object Account)> GoldOutlookAccounts(dynamic outlook)
    {
        dynamic accounts = outlook.Session.Accounts;
        var result = new List<(string Address, object Account)>();
        for (int i = 1, count = accounts.Count; i <= count; i++)
        {
            dynamic account = accounts.Item(i);
            string? address = account.SmtpAddress;
            if (!string.IsNullOrWhiteSpace(address)) result.Add((address.Trim(), (object)account));
        }
        return result;
    }

    private void ShowGoldMailAccounts()
    {
        var accounts = GoldOutlookAccounts((object)GoldOutlook());
        Send(new { goldAccounts = accounts.Select(account => account.Address).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray() });
    }

    private void CreateGoldMailDraft(JsonElement request)
    {
        string Field(string key) => request.GetProperty(key).GetString()?.Trim() ?? "";
        var to = Field("to");
        var sender = Field("sender");
        var subject = Field("subject");
        var body = Field("body");
        if (!MailAddress.TryCreate(to, out var address) || address.Address != to || to.Contains(';') || to.Contains(',') ||
            subject.Length == 0 || body.Length == 0 || sender.Length == 0)
            throw new ArgumentException("宛先1件、部署の送信元、件名と本文を確認してください。");

        dynamic outlook = GoldOutlook();
        var accounts = GoldOutlookAccounts((object)outlook).Where(account =>
            string.Equals(account.Address, sender, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (accounts.Length != 1)
            throw new InvalidOperationException("部署の送信元を特定できません。Outlookのアカウントを取得して選び直してください。");
        dynamic draft = outlook.CreateItem(0);
        draft.SendUsingAccount = (dynamic)accounts[0].Account;
        string? actualSender = draft.SendUsingAccount?.SmtpAddress;
        if (!string.Equals(actualSender, sender, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Outlookで部署の送信元を確認できなかったため、下書きの保存を中止しました。");
        draft.To = to;
        draft.CC = "";
        draft.Subject = subject;
        draft.Body = body.ReplaceLineEndings("\r\n");
        draft.Save();
        try { draft.Display(false); }
        catch (Exception ex) { throw new InvalidOperationException("保存しました。Outlookの下書きから開いてください。", ex); }
        Send(new { goldDraft = true });
    }
}
