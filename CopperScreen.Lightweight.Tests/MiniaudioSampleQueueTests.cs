using CopperScreen;

namespace CopperScreen.Tests;

public sealed class MiniaudioSampleQueueTests
{
	// Exercise the shortest Wolf reserve with the observed PAL and NTSC block
	// lengths. The device period crosses guest field boundaries on both boards.
	[Theory]
	[InlineData(961)]
	[InlineData(802)]
	public void FourFieldReserveHandlesPartialReadsAndTwoSlotRefills(int shortFieldPairs)
	{
		const int capacity = 4;
		var callback = new float[1024 * 2];
		var queue = new MiniaudioSampleQueue(callback.Length, capacity);
		int produced = 0, consumed = 0, field = 0;
		bool releasedTwo = false;
		for (int period = 0; period < 64; period++)
		{
			int demand = CopperScreenRuntime.CalculateFramesToRender(queue.QueuedBufferCount, true, capacity);
			for (int i = 0; i < demand; i++)
			{
				var block = new float[2 * (shortFieldPairs + (field++ & 1))];
				for (int n = 0; n < block.Length; n++) block[n] = ++produced;
				Assert.True(queue.TryEnqueue(block));
			}
			Assert.Equal(capacity, queue.QueuedBufferCount);
			Assert.True(queue.Dequeue(callback));
			Assert.InRange(queue.QueuedBufferCount, 2, 3);
			releasedTwo |= queue.QueuedBufferCount == 2;
			foreach (var value in callback) Assert.Equal((float)++consumed, value);
		}
		Assert.True(releasedTwo);
	}

	[Fact]
	public void JoinedConsumerResetReleasesFullAndPartialOldAudioBeforeRepriming()
	{
		var queue = new MiniaudioSampleQueue(4, 2);
		queue.TryEnqueue([1f, 2f, 3f, 4f]);
		queue.TryEnqueue([5f, 6f, 7f, 8f]);
		queue.Dequeue(new float[1]);
		// This fixture has no concurrent consumer; production joins it first.
		queue.ResetAfterConsumerStopped();
		Assert.Equal(0, queue.QueuedBufferCount);
		Assert.True(queue.TryEnqueue([9f, 10f]));
		var output = new float[4];
		queue.Dequeue(output);
		Assert.Equal([9f, 10f, 0f, 0f], output);
	}

	[Fact]
	public void ConsumerWakeTracksReleasedSlotsIncludingDiscardedEpochs()
	{
		var queue = new MiniaudioSampleQueue(4, 2);
		Assert.True(queue.TryEnqueue([1f, 2f, 3f, 4f]));
		Assert.False(queue.Dequeue(new float[1])); // A partial read frees no slot.
		Assert.True(queue.Dequeue(new float[3]));
		Assert.False(queue.Dequeue(new float[4]));
		Assert.True(queue.TryEnqueue([5f, 6f]));
		queue.DiscardQueuedSamples();
		var output = new float[4];
		Assert.True(queue.Dequeue(output));
		Assert.Equal(new float[4], output);
	}

	[Fact]
	public void DiscardDropsPartialAndQueuedOldAudioButKeepsNewGeneration()
	{
		var queue = new MiniaudioSampleQueue(4, 4);
		Assert.True(queue.TryEnqueue([1f, 2f, 3f, 4f]));
		Assert.True(queue.TryEnqueue([5f, 6f]));
		queue.Dequeue(new float[1]);
		queue.DiscardQueuedSamples();
		Assert.True(queue.TryEnqueue([7f, 8f]));
		var output = new float[4];
		queue.Dequeue(output);
		Assert.Equal([7f, 8f, 0f, 0f], output);
		Assert.Equal(0, queue.QueuedBufferCount);
	}

	[Fact]
	public void RepeatedDiscardOfFullQueueRecoversWithoutStaleSamples()
	{
		var queue = new MiniaudioSampleQueue(2, 2);
		Assert.True(queue.TryEnqueue([1f, 2f]));
		Assert.True(queue.TryEnqueue([3f, 4f]));
		queue.DiscardQueuedSamples();
		queue.DiscardQueuedSamples();
		var output = new float[4];
		queue.Dequeue(output);
		Assert.Equal(new float[4], output);
		Assert.True(queue.TryEnqueue([5f, 6f]));
		queue.Dequeue(output);
		Assert.Equal([5f, 6f, 0f, 0f], output);
	}

	[Fact]
	public void DequeuePreservesSamplesAcrossCallbackBoundaries()
	{
		var queue = new MiniaudioSampleQueue(samplesPerBuffer: 4, bufferCount: 3);
		Assert.True(queue.TryEnqueue([1f, 2f, 3f, 4f]));
		Assert.True(queue.TryEnqueue([5f, 6f, 7f, 8f]));

		var first = new float[3];
		queue.Dequeue(first);
		var second = new float[5];
		queue.Dequeue(second);

		Assert.Equal([1f, 2f, 3f], first);
		Assert.Equal([4f, 5f, 6f, 7f, 8f], second);
		Assert.Equal(0, queue.QueuedBufferCount);
	}

	[Fact]
	public void DequeueWritesSilenceAfterQueuedAudioRunsOut()
	{
		var queue = new MiniaudioSampleQueue(samplesPerBuffer: 4, bufferCount: 2);
		Assert.True(queue.TryEnqueue([0.25f, -0.25f]));
		var output = new float[4];

		queue.Dequeue(output);

		Assert.Equal([0.25f, -0.25f, 0f, 0f], output);
	}

	[Fact]
	public void FullQueueRejectsAdditionalBuffersAndRecoversAfterRead()
	{
		var queue = new MiniaudioSampleQueue(samplesPerBuffer: 2, bufferCount: 2);
		Assert.True(queue.TryEnqueue([1f, 2f]));
		Assert.True(queue.TryEnqueue([3f, 4f]));
		Assert.False(queue.TryEnqueue([5f, 6f]));

		queue.Dequeue(new float[2]);

		Assert.True(queue.TryEnqueue([5f, 6f]));
		Assert.Equal(2, queue.QueuedBufferCount);
	}
}
