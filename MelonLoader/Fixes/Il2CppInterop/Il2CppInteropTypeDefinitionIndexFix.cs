#if NET6_0_OR_GREATER

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Iced.Intel;
using Il2CppInterop.Common.XrefScans;
using Il2CppInterop.Runtime.Injection;
using FlowControl = Iced.Intel.FlowControl;

namespace MelonLoader.Fixes.Il2CppInterop
{
    // Herp: This just implements Signature Scanning for Il2CppInterop's MetadataCache_GetTypeInfoFromTypeDefinitionIndex_Hook
    internal class Il2CppInteropTypeDefinitionIndexFix
    {
        private static MethodInfo _findTargetMethod;
        private static MethodInfo _findTargetMethod_Prefix;
        
        private static MethodInfo _findSignature;
        
        private static Type _signatureDefinition;
        private static FieldInfo _signatureDefinition_pattern;
        private static FieldInfo _signatureDefinition_mask;
        private static FieldInfo _signatureDefinition_offset;
        private static FieldInfo _signatureDefinition_xref;
        
        private static List<object> _convertedSignatures;
        private static List<LemonTuple<string, string, int, bool>> _signaturesToAdd = new()
        {
            new(
                "", 
                "", 
                0,
                false),
        };

        internal static void Install()
        {
            if (_signaturesToAdd.Count <= 0)
                return;
            
            try
            {
                Type thisType = typeof(Il2CppInteropTypeDefinitionIndexFix);
                Type classInjectorType = typeof(ClassInjector);

                Type hookType = classInjectorType.Assembly.GetType("Il2CppInterop.Runtime.Injection.Hooks.MetadataCache_GetTypeInfoFromTypeDefinitionIndex_Hook");
                if (hookType == null)
                    throw new Exception("Failed to get MetadataCache_GetTypeInfoFromTypeDefinitionIndex_Hook");
                
                Type memoryUtilsType = classInjectorType.Assembly.GetType("Il2CppInterop.Runtime.MemoryUtils");
                if (memoryUtilsType == null)
                    throw new Exception("Failed to get MemoryUtils");
                
                Type injectorHelperType = classInjectorType.Assembly.GetType("Il2CppInterop.Runtime.Injection.InjectorHelpers");
                if (injectorHelperType == null)
                    throw new Exception("Failed to get InjectorHelpers");
                
                _findSignature =
                    memoryUtilsType.GetMethod("FindSignatureInModule", BindingFlags.Public | BindingFlags.Static);
                if (_findSignature == null)
                    throw new Exception("Failed to get MemoryUtils.FindSignatureInModule");
                
                _signatureDefinition = memoryUtilsType.GetNestedType("SignatureDefinition",
                    BindingFlags.Public | BindingFlags.Instance);
                if (_signatureDefinition == null)
                    throw new Exception("Failed to get MemoryUtils.SignatureDefinition");

                _signatureDefinition_pattern =
                    _signatureDefinition.GetField("pattern", BindingFlags.Public | BindingFlags.Instance);
                if (_signatureDefinition_pattern == null)
                    throw new Exception("Failed to get SignatureDefinition.pattern");

                _signatureDefinition_mask =
                    _signatureDefinition.GetField("mask", BindingFlags.Public | BindingFlags.Instance);
                if (_signatureDefinition_mask == null)
                    throw new Exception("Failed to get SignatureDefinition.mask");

                _signatureDefinition_offset =
                    _signatureDefinition.GetField("offset", BindingFlags.Public | BindingFlags.Instance);
                if (_signatureDefinition_offset == null)
                    throw new Exception("Failed to get SignatureDefinition.offset");

                _signatureDefinition_xref =
                    _signatureDefinition.GetField("xref", BindingFlags.Public | BindingFlags.Instance);
                if (_signatureDefinition_xref == null)
                    throw new Exception("Failed to get SignatureDefinition.xref");
                
                _findTargetMethod =
                    hookType.GetMethod("FindTargetMethod", BindingFlags.Public | BindingFlags.Instance);
                if (_findTargetMethod == null)
                    throw new Exception("Failed to get MetadataCache_GetTypeInfoFromTypeDefinitionIndex_Hook.FindTargetMethod");
            
                _findTargetMethod_Prefix = thisType.GetMethod(nameof(FindTargetMethod_Prefix),
                    BindingFlags.NonPublic | BindingFlags.Static);
                    
                MelonDebug.Msg("Getting Il2CppInterop MetadataCache_GetTypeInfoFromTypeDefinitionIndex_Hook Signatures...");
                GetSignatures();
                
                MelonDebug.Msg("Patching Il2CppInterop MetadataCache_GetTypeInfoFromTypeDefinitionIndex_Hook.FindTargetMethod...");
                Core.HarmonyInstance.Patch(_findTargetMethod,
                    new HarmonyMethod(_findTargetMethod_Prefix));
            }
            catch (Exception e)
            {
                MelonLogger.Error(e);
            }
        }
        
        private static bool FindTargetMethod_Prefix(ref nint __result)
        {
            ProcessModule Il2CppModule = Process.GetCurrentProcess()
                .Modules.OfType<ProcessModule>()
                .Single((x) => x.ModuleName is 
                    "GameAssembly.dylib" or 
                    "libGameAssembly.dylib" or 
                    "GameAssembly.so" or 
                    "libGameAssembly.so" or 
                    "GameAssembly.dll" or 
                    "UserAssembly.dll" 
                               || string.Equals(x.ModuleName, "GameAssembly.dll", StringComparison.OrdinalIgnoreCase)
                               || string.Equals(x.ModuleName, "UserAssembly.dll", StringComparison.OrdinalIgnoreCase));
            var targetMethod = _convertedSignatures
                .Select(s => _findSignature.Invoke(null, [Il2CppModule, s]))
                .FirstOrDefault(p => p != null && (nint)p != 0);
            if (targetMethod == null)
                return true;
            nint targetMethodPtr = (nint)targetMethod;
            if (targetMethodPtr == 0)
                return true;
            MelonLogger.Msg("Found Signature: " + targetMethodPtr);
            __result = targetMethodPtr;
            return false;
        }
        
        private static object ConvertTupleToSignature(LemonTuple<string, string, int, bool> tuple)
        {
            object newSig = Activator.CreateInstance(_signatureDefinition);
            _signatureDefinition_pattern.SetValue(newSig, tuple.Item1);
            _signatureDefinition_mask.SetValue(newSig, tuple.Item2);
            _signatureDefinition_offset.SetValue(newSig, tuple.Item3);
            _signatureDefinition_xref.SetValue(newSig, tuple.Item4);
            return newSig;
        }
        
        private static void GetSignatures()
        {
            _convertedSignatures = new();
            int sigCount = _signaturesToAdd.Count;
            for (int i = 0; i < sigCount; i++)
                _convertedSignatures.Insert(i, ConvertTupleToSignature(_signaturesToAdd[i]));
        }
    }
}

#endif
