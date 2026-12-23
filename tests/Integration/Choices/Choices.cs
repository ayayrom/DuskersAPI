using System;
using BepInEx;

// Two plugins in one assembly. Only one needs Supplier. Neither references DuskersAPI.
[BepInPlugin("test.duskers.dependent", "Dependent", "1.0.0")]
[BepInDependency("test.duskers.supplier")]
[BepInDependency("test.duskers.extra", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Dependent : BaseUnityPlugin
{
    private void Awake() => AppDomain.CurrentDomain.SetData("test.duskers.dependent", true);
}

[BepInPlugin("test.duskers.extra", "Extra", "1.0.0")]
public sealed class Extra : BaseUnityPlugin
{
    private void Awake() => AppDomain.CurrentDomain.SetData("test.duskers.extra", true);
}
