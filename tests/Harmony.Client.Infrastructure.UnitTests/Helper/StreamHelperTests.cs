using Harmony.Client.Infrastructure.Helper;
using Shouldly;
using Xunit;

namespace Harmony.Client.Infrastructure.UnitTests.Helper
{
    /// <summary>
    /// A card attachment is read into memory before it is uploaded (#49). A browser file stream can return fewer bytes
    /// than asked for in one read, so the stand-in stream returns one byte per read.
    /// </summary>
    public class StreamHelperTests
    {
        [Fact]
        [Trait("Bug", "49")]
        public async Task ReadAllBytesAsync_StreamReturnsOneBytePerRead_ReturnsWholeContent()
        {
            var content = Enumerable.Range(1, 64).Select(value => (byte)value).ToArray();
            await using var stream = new OneBytePerReadStream(content);

            var bytes = await StreamHelper.ReadAllBytesAsync(stream, content.Length, TestContext.Current.CancellationToken);

            bytes.ShouldBe(content);
        }

        [Fact]
        [Trait("Bug", "49")]
        public async Task ReadAllBytesAsync_StreamShorterThanLength_Throws()
        {
            await using var stream = new OneBytePerReadStream([1, 2, 3]);

            await Should.ThrowAsync<EndOfStreamException>(
                () => StreamHelper.ReadAllBytesAsync(stream, 4, TestContext.Current.CancellationToken));
        }

        /// <summary>A read-only stream that returns at most one byte per read.</summary>
        private sealed class OneBytePerReadStream(byte[] content) : MemoryStream(content, writable: false)
        {
            public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 1));

            public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 1)]);

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
                base.ReadAsync(buffer, offset, Math.Min(count, 1), cancellationToken);

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
                base.ReadAsync(buffer[..Math.Min(buffer.Length, 1)], cancellationToken);
        }
    }
}
