namespace Harmony.Client.Infrastructure.Helper
{
    public static class StreamHelper
    {
        /// <summary>Reads <paramref name="length"/> bytes from <paramref name="stream"/>, such as a file the user picked.</summary>
        public static async Task<byte[]> ReadAllBytesAsync(Stream stream, long length, CancellationToken cancellationToken = default)
        {
            var buffer = new byte[length];
            await stream.ReadAsync(buffer, cancellationToken);
            return buffer;
        }
    }
}
