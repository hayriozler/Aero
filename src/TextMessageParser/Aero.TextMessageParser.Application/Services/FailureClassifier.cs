using Microsoft.EntityFrameworkCore;
using System.Data.Common;

namespace Aero.TextMessageParser.Application.Services;

public static class FailureClassifier
{
    public static bool IsTransient(Exception exception) => exception switch
    {
        TimeoutException => true,
        IOException => true,
        HttpRequestException => true,
        DbException => true,
        DbUpdateException => true,
        _ => false
    };
}
