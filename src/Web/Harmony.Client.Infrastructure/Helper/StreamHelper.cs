namespace Harmony.Client.Infrastructure.Helper
{
    public static class StreamHelper
    {
        /// <summary>
        /// Reads exactly <paramref name="length"/> bytes from <paramref name="stream"/>, such as a file the user picked.
        /// One read can return fewer bytes, so this reads until the buffer is full (#49).
        /// </summary>
        /// <exception cref="EndOfStreamException">The stream ends before <paramref name="length"/> bytes.</exception>
        public static async Task<byte[]> ReadAllBytesAsync(Stream stream, long length, CancellationToken cancellationToken = default)
        {
            var buffer = new byte[length];
            await stream.ReadExactlyAsync(buffer, cancellationToken);
            return buffer;
        }
    }
}
