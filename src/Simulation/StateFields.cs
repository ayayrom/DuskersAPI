using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DuskersAPI
{
    // Only names from the compiled schemas are used for lookup. Wire data contains
    // fixed-width values in declaration order, never reflection instructions.
    internal sealed class StateFields
    {
        private readonly FieldInfo[] fields;
        internal StateFields(Type type, params string[] names) =>
            fields = Array.ConvertAll(names, name => Field(type, name));

        internal static FieldInfo Field(Type type, string name)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.DeclaredOnly;
            for (var current = type; current != null; current = current.BaseType)
            {
                var field = current.GetField(name, flags) ?? current.GetField("<" + name + ">k__BackingField", flags);
                if (field != null) return field;
            }
            throw new MissingFieldException(type.Name, name);
        }

        internal void Write(BinaryWriter w, object target)
        {
            foreach (var field in fields)
            {
                object value = field.GetValue(target);
                if (value is bool flag) w.Write(flag);
                else if (value is float real) w.Write(real);
                else if (value is int number) w.Write(number);
                else if (field.FieldType.IsEnum) w.Write(Convert.ToInt32(value));
                else if (value is Vector2 point) { w.Write(point.x); w.Write(point.y); }
                else if (value is Vector3 vector) w.Vector(vector);
                else throw new InvalidOperationException("Unsupported checkpoint field " + field.Name);
            }
        }

        internal Action Read(BinaryReader r, object target)
        {
            var values = new object[fields.Length];
            for (int i = 0; i < fields.Length; i++)
            {
                var type = fields[i].FieldType;
                if (type == typeof(bool)) values[i] = r.Flag();
                else if (type == typeof(float)) values[i] = r.Real(-10000000, 10000000);
                else if (type == typeof(int)) values[i] = r.Number(-10000000, 10000000);
                else if (type == typeof(Vector2)) values[i] = new Vector2(r.Real(), r.Real());
                else if (type == typeof(Vector3)) values[i] = r.Vector();
                else if (type.IsEnum)
                {
                    object value = Enum.ToObject(type, r.ReadInt32());
                    if (!Enum.IsDefined(type, value)) throw new InvalidDataException("Invalid " + type.Name);
                    values[i] = value;
                }
                else throw new InvalidDataException("Unexpected field in checkpoint schema.");
            }
            return () =>
            {
                for (int i = 0; i < fields.Length; i++) fields[i].SetValue(target, values[i]);
            };
        }
    }

    internal static class CheckpointTargets
    {
        internal static void Vector(this BinaryWriter w, Vector3 point)
        { w.Write(point.x); w.Write(point.y); w.Write(point.z); }

        internal static Vector3 Vector(this BinaryReader r) => new Vector3(r.Real(), r.Real(), r.Real());

        internal static void Reference(this BinaryWriter w, object target, bool optional = true)
        {
            var native = target as Object;
            var key = native == null ? null : MissionEntities.Identify(native);
            if (key == null)
            {
                if (!optional) throw new InvalidOperationException("Missing required mission entity.");
                w.Write((byte)0);
                return;
            }
            w.Write((byte)(1 + (int)key.Kind));
            w.Write(key.Number);
        }

        internal static T Reference<T>(this BinaryReader r, bool optional = true) where T : class
        {
            int kind = r.ReadByte() - 1;
            if (kind == -1 && optional) return null;
            if (kind < 0 || kind > (int)EntityKind.ShipUpgrade) throw new InvalidDataException("Invalid entity kind.");
            var key = new EntityKey((EntityKind)kind, r.Number(1, 100000000));
            if (!(MissionEntities.Resolve(key) is T target)) throw new InvalidDataException("Missing mission entity " + key);
            return target;
        }
    }
}
