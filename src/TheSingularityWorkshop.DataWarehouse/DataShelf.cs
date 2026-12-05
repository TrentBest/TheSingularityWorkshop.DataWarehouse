using System.Numerics;
using System.Runtime.InteropServices;

namespace TheSingularityWorkshop.DataWarehouse;

/// <summary>
/// A dynamically growable typed shelf whose contiguous allocation is carved from shared DataLake regions.
/// </summary>
/// <typeparam name="T">The unmanaged record stored in every slot.</typeparam>
/// <remarks>
/// Resolving a valid handle to a slot is O(1): validate three integers, then calculate
/// base address + slot * sizeof(T). Allocation uses a free-slot stack; no per-record objects
/// or dictionary lookup are required on the access path. Capacity growth relocates the shelf
/// allocation and therefore requires the caller to quiesce all refs and raw addresses first.
/// </remarks>
public sealed unsafe class DataShelf<T> : IDisposable where T : unmanaged
{
    private readonly DataLake _lake;
    private LinkedListNode<IDisposable>? _ownerNode;
    private Action<LinkedListNode<IDisposable>>? _unregisterOwner;
    private DataLakeAllocation _allocation;
    private void* _baseAddress;
    private nuint _allocationSize;
    private int[] _freeSlots;
    private int[] _generations;
    private ulong[] _alive;
    private ulong[] _dirty;
    private int _freeCount;
    private int _disposed;

    /// <summary>Process-local identity of this shelf.</summary>
    public int Id { get; }
    /// <summary>Current number of slots.</summary>
    public int Capacity { get; private set; }
    /// <summary>Requested page alignment for this shelf, in bytes.</summary>
    public int PageSize { get; }
    /// <summary>Size of one unmanaged record, in bytes.</summary>
    public int ElementSize => sizeof(T);
    /// <summary>Logical payload bytes represented by the current capacity, excluding buddy-block rounding.</summary>
    public long PayloadBytes => checked((long)Capacity * sizeof(T));
    /// <summary>
    /// Bytes occupied by the elements of the managed free-slot, generation, alive, and dirty arrays.
    /// Excludes CLR array/object headers and allocator metadata.
    /// </summary>
    public long MetadataBytes => checked(
        ((long)_freeSlots.Length + _generations.Length) * sizeof(int) +
        ((long)_alive.Length + _dirty.Length) * sizeof(ulong));
    /// <summary>Number of currently allocated live slots.</summary>
    public int AliveCount { get; private set; }
    /// <summary>Number of live slots currently marked dirty.</summary>
    public int DirtyCount { get; private set; }
    /// <summary>
    /// Returns the raw native allocation address. This unsafe escape hatch bypasses handle validation;
    /// callers must enforce bounds, exclusive access, and lifetime. The address becomes invalid after
    /// capacity growth or disposal; zero is returned after disposal.
    /// </summary>
    public nint BaseAddress => IsDisposed ? 0 : (nint)_baseAddress;
    /// <summary>Current buddy-block extent in bytes; retained as a size diagnostic after disposal.</summary>
    public long AllocatedBytes => checked((long)_allocationSize);

    internal DataShelf(DataLake lake, int capacity, int pageSize)
    {
        ArgumentNullException.ThrowIfNull(lake);
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        if (pageSize < 64 || (pageSize & (pageSize - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Page size must be a power of two and at least 64 bytes.");

        _lake = lake;
        Capacity = capacity;
        PageSize = pageSize;
        Id = ShelfIdentity.Next();

        var requestedBytes = DataLakeSizing.CalculatePayloadBytes((nuint)capacity, (nuint)sizeof(T));
        var bitmapLength = checked((int)(((long)capacity + 63) / 64));

        // Allocate all managed metadata before acquiring native memory. If any managed
        // allocation fails, construction exits without leaving a native allocation behind.
        _freeSlots = new int[capacity];
        _generations = new int[capacity];
        _alive = new ulong[bitmapLength];
        _dirty = new ulong[bitmapLength];

        for (var i = 0; i < capacity; i++)
        {
            _freeSlots[i] = capacity - 1 - i;
            _generations[i] = 1;
        }
        _freeCount = capacity;

        // The lake owns the backing region; this shelf owns only its allocated page run.
        _allocation = lake.AllocateAligned(requestedBytes, (nuint)Math.Max(pageSize, lake.PageSize));
        _baseAddress = _allocation.Pointer;
        _allocationSize = _allocation.ByteCount;
    }

    internal void AttachOwner(LinkedListNode<IDisposable> node, Action<LinkedListNode<IDisposable>> unregisterOwner)
    {
        _ownerNode = node;
        _unregisterOwner = unregisterOwner;
    }

    /// <summary>
    /// Ensures at least the requested number of slots. Existing handles remain valid, but all
    /// refs and raw addresses obtained before growth become invalid and must no longer be used.
    /// The caller must ensure exclusive, quiescent access for the duration of this operation.
    /// </summary>
    public void EnsureCapacity(int minimumCapacity)
    {
        ThrowIfDisposed();
        if (minimumCapacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(minimumCapacity));
        if (minimumCapacity <= Capacity) return;

        var newFreeSlots = new int[minimumCapacity];
        Array.Copy(_freeSlots, newFreeSlots, _freeCount);

        var newGenerations = new int[minimumCapacity];
        Array.Copy(_generations, newGenerations, Capacity);
        Array.Fill(newGenerations, 1, Capacity, minimumCapacity - Capacity);

        var newBitmapLength = checked((int)(((long)minimumCapacity + 63) / 64));
        var newAlive = new ulong[newBitmapLength];
        var newDirty = new ulong[newBitmapLength];
        Array.Copy(_alive, newAlive, _alive.Length);
        Array.Copy(_dirty, newDirty, _dirty.Length);

        var requestedBytes = DataLakeSizing.CalculatePayloadBytes((nuint)minimumCapacity, (nuint)sizeof(T));
        var replacement = _lake.AllocateAligned(requestedBytes, (nuint)Math.Max(PageSize, _lake.PageSize));

        // New lake allocations are zeroed. Copy the old payload bytes, preserving live records
        // and the contents of free slots while leaving newly added capacity zero-initialized.
        var oldPayloadBytes = checked((long)((nuint)Capacity * (nuint)sizeof(T)));
        Buffer.MemoryCopy(_baseAddress, replacement.Pointer, checked((long)replacement.ByteCount), oldPayloadBytes);

        var nextFreeCount = _freeCount;
        for (var slot = minimumCapacity - 1; slot >= Capacity; slot--)
            newFreeSlots[nextFreeCount++] = slot;

        var previousAllocation = _allocation;
        _allocation = replacement;
        _baseAddress = replacement.Pointer;
        _allocationSize = replacement.ByteCount;
        _freeSlots = newFreeSlots;
        _generations = newGenerations;
        _alive = newAlive;
        _dirty = newDirty;
        _freeCount = nextFreeCount;
        Capacity = minimumCapacity;

        // The shelf now points at the replacement. Release the old run only after committing
        // the new pointer and metadata so an allocation failure cannot strand the live shelf.
        _lake.FreeAligned(previousAllocation);
    }

    /// <summary>Allocates a free slot, clears its payload, marks it alive and dirty, and returns its handle.</summary>
    public bool TryAllocate(out DataHandle handle)
    {
        ThrowIfDisposed();
        if (_freeCount == 0)
        {
            handle = default;
            return false;
        }

        var slot = _freeSlots[--_freeCount];
        SetBit(_alive, slot);
        if (!GetBit(_dirty, slot)) DirtyCount++;
        SetBit(_dirty, slot);
        AliveCount++;
        NativeMemory.Clear((byte*)_baseAddress + checked((nuint)slot * (nuint)sizeof(T)), (nuint)sizeof(T));
        handle = new DataHandle(Id, slot, _generations[slot]);
        return true;
    }

    /// <summary>Returns a mutable reference and marks the slot dirty before exposing it.</summary>
    public ref T GetRef(DataHandle handle)
    {
        var slot = Validate(handle);
        if (!GetBit(_dirty, slot)) { SetBit(_dirty, slot); DirtyCount++; }
        return ref ((T*)_baseAddress)[slot];
    }

    /// <summary>Returns a read-only reference without changing the dirty state.</summary>
    public ref readonly T Read(DataHandle handle)
    {
        var slot = Validate(handle);
        return ref ((T*)_baseAddress)[slot];
    }

    /// <summary>Returns the current generation-checked handle for a live slot index.</summary>
    public bool TryGetHandle(int slot, out DataHandle handle)
    {
        ThrowIfDisposed();
        if ((uint)slot >= (uint)Capacity || !GetBit(_alive, slot))
        {
            handle = default;
            return false;
        }

        handle = new DataHandle(Id, slot, _generations[slot]);
        return true;
    }

    /// <summary>Returns whether the supplied handle identifies a live slot in this shelf.</summary>
    public bool IsAlive(DataHandle handle) =>
        !IsDisposed && handle.ShelfId == Id && (uint)handle.Slot < (uint)Capacity &&
        _generations[handle.Slot] == handle.Generation && GetBit(_alive, handle.Slot);

    /// <summary>Returns whether a valid live slot is currently dirty.</summary>
    public bool IsDirty(DataHandle handle)
    {
        var slot = Validate(handle);
        return GetBit(_dirty, slot);
    }

    /// <summary>Clears the dirty bit; returns false if the slot was already clean.</summary>
    public bool MarkClean(DataHandle handle)
    {
        var slot = Validate(handle);
        if (!GetBit(_dirty, slot)) return false;
        ClearBit(_dirty, slot);
        DirtyCount--;
        return true;
    }

    /// <summary>Frees a live slot and advances its generation; returns false for a stale or non-live handle.</summary>
    public bool TryFree(DataHandle handle)
    {
        ThrowIfDisposed();
        if (!IsAlive(handle)) return false;
        var slot = handle.Slot;
        ClearBit(_alive, slot);
        if (GetBit(_dirty, slot)) { ClearBit(_dirty, slot); DirtyCount--; }
        AliveCount--;
        // Never wrap a generation: an exhausted slot is retired permanently so an ancient
        // handle can never become valid again through an ABA-style generation collision.
        if (_generations[slot] != int.MaxValue)
        {
            _generations[slot]++;
            _freeSlots[_freeCount++] = slot;
        }
        return true;
    }

    /// <summary>Copies dirty slot indexes in ascending order into the destination and returns the number written.</summary>
    public int CopyDirtySlots(Span<int> destination)
    {
        ThrowIfDisposed();
        if (destination.IsEmpty || DirtyCount == 0) return 0;

        var written = 0;
        for (var wordIndex = 0; wordIndex < _dirty.Length && written < destination.Length; wordIndex++)
        {
            var word = _dirty[wordIndex];
            while (word != 0 && written < destination.Length)
            {
                var bit = BitOperations.TrailingZeroCount(word);
                var slot = (wordIndex * 64) + bit;
                if (slot < Capacity) destination[written++] = slot;
                word &= word - 1;
            }
        }
        return written;
    }

    private int Validate(DataHandle handle)
    {
        ThrowIfDisposed();
        if (handle.ShelfId != Id || (uint)handle.Slot >= (uint)Capacity ||
            handle.Generation != _generations[handle.Slot] || !GetBit(_alive, handle.Slot))
            throw new InvalidOperationException("The data handle is stale, invalid, or belongs to another shelf.");
        return handle.Slot;
    }

    private static bool GetBit(ulong[] bits, int index) => (bits[index >> 6] & (1UL << (index & 63))) != 0;
    private static void SetBit(ulong[] bits, int index) => bits[index >> 6] |= 1UL << (index & 63);
    private static void ClearBit(ulong[] bits, int index) => bits[index >> 6] &= ~(1UL << (index & 63));
    private bool IsDisposed => Volatile.Read(ref _disposed) != 0;
    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(IsDisposed, this);

    /// <summary>Returns this shelf's page run to the lake exactly once.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _lake.FreeAligned(_allocation);
        _allocation = default;
        _baseAddress = null;
        AliveCount = 0;
        DirtyCount = 0;

        // Remove the disposed shelf from the warehouse's ownership set immediately. This
        // prevents a long-lived warehouse from retaining every shelf ever created.
        var ownerNode = _ownerNode;
        var unregisterOwner = _unregisterOwner;
        _ownerNode = null;
        _unregisterOwner = null;
        if (ownerNode is not null)
            unregisterOwner?.Invoke(ownerNode);

        GC.SuppressFinalize(this);
    }
}
