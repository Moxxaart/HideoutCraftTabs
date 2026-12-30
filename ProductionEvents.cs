using EFT.Hideout;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using NativeItems = Il2CppSystem.Collections.Generic.IEnumerable<EFT.InventoryLogic.Item>;

namespace HideoutCraftTabs;

[Flags]
internal enum ProductionChanges
{
    None = 0,
    Status = 1,
    Order = 2,
    Inventory = 4,
    All = Status | Order | Inventory
}

internal sealed class ProductionEvents : IDisposable
{
    private readonly ItemsProducerBase producer;
    private readonly IProductionStorage? storage;
    private readonly Action signalChanged;
    private readonly Action<ItemsProducerBase, ProducingItemController> started;
    private readonly Action<ItemsProducerBase, Il2CppReferenceArray<Item>, ProducingItemController> completed;
    private readonly Action<NativeItems> collected;
    private readonly Action<IProductionStorage> countChanged;
    private readonly Action<Item> inventoryChanged;
    private int pending;

    internal ProductionEvents(ItemsProducerBase producer)
    {
        this.producer = producer;
        storage = producer.CompleteItemsStorage;
        signalChanged = () => Mark(ProductionChanges.Status | ProductionChanges.Order);
        started = (_, _) => Mark(ProductionChanges.All);
        completed = (_, _, _) => Mark(ProductionChanges.All);
        collected = _ => Mark(ProductionChanges.All);
        countChanged = _ => Mark(ProductionChanges.All);
        inventoryChanged = _ => Mark(ProductionChanges.Inventory);
        try
        {
            producer.OnProduceStatusChanged += signalChanged;
            producer.OnProductionStarted += started;
            producer.OnProductionComplete += completed;
            producer.OnGetProducedItems += collected;
            producer.OnItemChanged += inventoryChanged;
            if (storage != null)
                storage.OnCompleteItemsCountChanged += countChanged;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void Mark(ProductionChanges changes) => Interlocked.Or(ref pending, (int)changes);
    internal ProductionChanges Consume() => (ProductionChanges)Interlocked.Exchange(ref pending, 0);

    public void Dispose()
    {
        if (storage != null)
            storage.OnCompleteItemsCountChanged -= countChanged;
        producer.OnProduceStatusChanged -= signalChanged;
        producer.OnProductionStarted -= started;
        producer.OnProductionComplete -= completed;
        producer.OnGetProducedItems -= collected;
        producer.OnItemChanged -= inventoryChanged;
    }
}
