using System.Data;
using System.Threading;
using System.Threading.Tasks;

namespace Majorsilence.Reporting.Data
{
    /// <summary>
    /// Implemented by an <see cref="IDbConnection"/> that has to wait for an answer to know whether it can be
    /// used, which <see cref="IDbConnection.Open"/> cannot do in a browser. The designer uses it to test a connection.
    /// </summary>
    public interface IAsyncDataConnection
    {
        /// <summary>Opens the connection, or fails with the reason it cannot be used.</summary>
        Task OpenAsync(CancellationToken cancellationToken = default);
    }
}
