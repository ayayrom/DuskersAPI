using BepInEx;
using DuskersAPI;

// A real plugin that the fixture can remove between process launches.
[BepInPlugin("test.duskers.supplier", "Equipment supplier", "1.0.0")]
[BepInDependency(Plugin.PluginId)]
public sealed class Supplier : BaseUnityPlugin
{
    private void Awake()
    {
        var owner = Mods.Register(this);
        Equipment.Items.Register(owner, "spool", new ItemSpec("Spool"));
        Equipment.Items.Register(owner, "beacon", new ItemSpec("Beacon", ItemKind.DroneUpgrade,
            upgrade: new UpgradeSpec(capacity: 4, requiresArming: true, duration: 0.2f, cooldown: 0.5f, wearPerUse: 0.1f)));
        Equipment.Items.Register(owner, "dish", new ItemSpec("Dish", ItemKind.ShipUpgrade));
        Equipment.Items.Register(owner, "bay", new ItemSpec("Bay", ItemKind.PermanentSystem));
        Equipment.Recipes.Register(owner, "wind", new Recipe(new[] { new Ingredient("test.duskers.supplier:spool", 2) },
            new[] { new Ingredient("test.duskers.supplier:beacon") }));
        Equipment.Modifications.Register(owner, "battery", new ModificationSpec("Battery",
            item => item.Kind == ItemKind.DroneUpgrade, extraCharges: 1));
    }
}
