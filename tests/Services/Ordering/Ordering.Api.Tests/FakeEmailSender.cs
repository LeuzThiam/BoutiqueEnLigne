using Ordering.Application;

namespace Ordering.Api.Tests;

// Remplace DevelopmentEmailSender dans les tests, pour pouvoir vérifier qu'un email de
// confirmation a bien (ou n'a pas) été envoyé sans dépendre d'un vrai serveur SMTP.
public sealed class FakeEmailSender : IEmailSender
{
    public List<(string To, string Subject, string Body)> SentEmails { get; } = [];

    public Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken)
    {
        SentEmails.Add((to, subject, body));
        return Task.CompletedTask;
    }
}
