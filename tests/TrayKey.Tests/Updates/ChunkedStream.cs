// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>A response body that arrives in pieces of a chosen size, with no length known in advance, and that can then go quiet the way a dead
/// connection does: a read that waits until it is cancelled. A pause before each read makes a slow line that never quite stops.</summary>
internal sealed class ChunkedStream(byte[] data, int chunkSize, bool stallWhenDone = false, TimeSpan delayPerRead = default) : Stream
{
    private int position;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => position;
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (delayPerRead > TimeSpan.Zero)
        {
            await Task.Delay(delayPerRead, cancellationToken).ConfigureAwait(false);
        }

        if (position >= data.Length)
        {
            if (stallWhenDone)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            }

            return 0;
        }

        int count = Math.Min(Math.Min(chunkSize, buffer.Length), data.Length - position);
        data.AsMemory(position, count).CopyTo(buffer);
        position += count;
        return count;
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
