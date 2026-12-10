using Fantasy.Shared.Responses;

namespace Fantasy.Backend.Helpers;

public interface IMailHelper
{
    Task<ActionResponse<string>> SendMailAsync(string toName, string toEmail, string subject, string body, string language);
}
