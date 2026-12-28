using System.Reflection;
using System.Reflection.Emit;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using SampleContract;

namespace EasyReasy.Plugins.Tests.TestUtilities
{
    /// <summary>A plugin's server assembly written by a test, for what a compiled one cannot be without failing to build or always failing to load.</summary>
    public sealed class EmittedPlugin
    {
        private readonly ModuleBuilder _module;

        private EmittedPlugin(ModuleBuilder module)
        {
            _module = module;
        }

        public static void Write(string path, Action<EmittedPlugin> add)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            PersistedAssemblyBuilder assembly = Assembly(name, new Version(1, 0, 0, 0));
            add(new EmittedPlugin(assembly.DefineDynamicModule(name)));
            assembly.Save(path);
        }

        /// <summary>An entry class that registers nothing.</summary>
        public void AddEntry(string name)
        {
            DefineEntry(name).CreateType();
        }

        public void AddThrowingEntry(string message)
        {
            TypeBuilder type = DefineEntry("Throwing");
            ILGenerator body = type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, Type.EmptyTypes).GetILGenerator();
            body.Emit(OpCodes.Ldstr, message);
            body.Emit(OpCodes.Newobj, typeof(InvalidOperationException).GetConstructor([typeof(string)])!);
            body.Emit(OpCodes.Throw);
            type.CreateType();
        }

        /// <summary>An abstract class implementing the entry interface, which is no entry.</summary>
        public void AddUnfinishedEntry()
        {
            TypeBuilder type = _module.DefineType("Unfinished", TypeAttributes.Public | TypeAttributes.Abstract, typeof(object), [typeof(ISamplePlugin)]);
            type.DefineMethod(nameof(ISamplePlugin.Configure), MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Abstract, typeof(void), [typeof(ISamplePluginBuilder)]);
            type.CreateType();
        }

        /// <summary>A method, which nothing calls, that uses <paramref name="version"/> of the assembly <paramref name="name"/>.</summary>
        public void AddUseOf(string name, Version version)
        {
            TypeBuilder used = Assembly(name, version).DefineDynamicModule(name).DefineType("Used", TypeAttributes.Public);
            used.CreateType();

            TypeBuilder type = _module.DefineType("Using", TypeAttributes.NotPublic);
            ILGenerator body = type.DefineMethod("Use", MethodAttributes.Public, typeof(void), Type.EmptyTypes).GetILGenerator();
            body.Emit(OpCodes.Ldtoken, used);
            body.Emit(OpCodes.Pop);
            body.Emit(OpCodes.Ret);
            type.CreateType();
        }

        /// <summary>A type that is not public and whose base is in an assembly that is not there.</summary>
        public void AddInternalTypeWithAMissingBase()
        {
            TypeBuilder missing = Assembly("Missing", new Version(1, 0, 0, 0)).DefineDynamicModule("Missing").DefineType("Base", TypeAttributes.Public);
            missing.DefineDefaultConstructor(MethodAttributes.Public);
            missing.CreateType();
            _module.DefineType("Orphan", TypeAttributes.NotPublic, missing).CreateType();
        }

        /// <summary>A public type with an attribute from an assembly that is not there, which shows only when its attributes are read.</summary>
        public void AddTypeWithAMissingAttribute()
        {
            TypeBuilder missing = Assembly("Missing", new Version(1, 0, 0, 0)).DefineDynamicModule("Missing").DefineType("MissingAttribute", TypeAttributes.Public, typeof(Attribute));
            ConstructorBuilder constructor = missing.DefineDefaultConstructor(MethodAttributes.Public);
            missing.CreateType();
            TypeBuilder type = _module.DefineType("MarkedController", TypeAttributes.Public, typeof(ControllerBase));
            type.SetCustomAttribute(new CustomAttributeBuilder(constructor, []));
            type.CreateType();
        }

        /// <summary>An entry class that is not public, which is no entry.</summary>
        public void AddInternalEntry()
        {
            DefineEntry("Internal", TypeAttributes.NotPublic).CreateType();
        }

        /// <summary>A controller with one action on the route <paramref name="template"/>, whose endpoint has a name when one is given.</summary>
        public void AddController(string template, string name = "EmittedController", string? endpointName = null)
        {
            TypeBuilder type = _module.DefineType(name, TypeAttributes.Public, typeof(ControllerBase));
            MethodBuilder action = type.DefineMethod("Get", MethodAttributes.Public, typeof(void), Type.EmptyTypes);
            action.GetILGenerator().Emit(OpCodes.Ret);
            action.SetCustomAttribute(new CustomAttributeBuilder(typeof(HttpGetAttribute).GetConstructor([typeof(string)])!, [template]));
            if (endpointName != null)
            {
                action.SetCustomAttribute(new CustomAttributeBuilder(typeof(EndpointNameAttribute).GetConstructor([typeof(string)])!, [endpointName]));
            }

            type.CreateType();
        }

        /// <summary>A controller whose one action takes a parameter of each of <paramref name="parameters"/>, from the services or, one at most, the body.</summary>
        public void AddControllerTaking(params Type[] parameters)
        {
            TypeBuilder type = _module.DefineType("TakingController", TypeAttributes.Public, typeof(ControllerBase));
            type.SetCustomAttribute(new CustomAttributeBuilder(typeof(ApiControllerAttribute).GetConstructor(Type.EmptyTypes)!, []));
            MethodBuilder action = type.DefineMethod("Take", MethodAttributes.Public, typeof(void), parameters);
            for (int index = 1; index <= parameters.Length; index++)
            {
                action.DefineParameter(index, ParameterAttributes.None, $"parameter{index}");
            }

            action.GetILGenerator().Emit(OpCodes.Ret);
            action.SetCustomAttribute(new CustomAttributeBuilder(typeof(HttpPostAttribute).GetConstructor([typeof(string)])!, ["take"]));
            type.CreateType();
        }

        private static PersistedAssemblyBuilder Assembly(string name, Version version)
        {
            return new PersistedAssemblyBuilder(new AssemblyName(name) { Version = version }, typeof(object).Assembly);
        }

        private TypeBuilder DefineEntry(string name, TypeAttributes visibility = TypeAttributes.Public)
        {
            TypeBuilder type = _module.DefineType(name, visibility | TypeAttributes.Class, typeof(object), [typeof(ISamplePlugin)]);
            MethodBuilder method = type.DefineMethod(nameof(ISamplePlugin.Configure), MethodAttributes.Public | MethodAttributes.Virtual, typeof(void), [typeof(ISamplePluginBuilder)]);
            method.GetILGenerator().Emit(OpCodes.Ret);
            return type;
        }
    }
}
