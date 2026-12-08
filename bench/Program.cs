using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using UProveCrypto;
using UProveSample;

namespace UProveBench
{
    internal sealed class PresentationContext
    {
        internal IssuerParameters IssuerParameters;
        internal UProveKeyAndToken KeyAndToken;
        internal byte[][] Attributes;
        internal int[] Disclosed;
        internal byte[] Scope;
    }

    internal struct Sample
    {
        internal long UserDuration;
        internal long RpDuration;
    }

    internal static class Program
    {
        private const string SystemName = "uprove";
        private const string UpstreamRevision = "b61315e0b8b4afbd932dea394a26b37d1f1cf322";

        private static int ReadCount(string name, int defaultValue, int minimum)
        {
            string text = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrEmpty(text))
            {
                return defaultValue;
            }
            int value;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) || value < minimum)
            {
                throw new ArgumentException(name + " must be a decimal integer greater than or equal to " + minimum);
            }
            return value;
        }

        private static T InvokeSample<T>(string methodName, params object[] arguments)
        {
            MethodInfo method = typeof(SDKSample).GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null)
            {
                throw new MissingMethodException(typeof(SDKSample).FullName, methodName);
            }
            return (T)method.Invoke(null, arguments);
        }

        private static PresentationContext CreatePresentation()
        {
            byte[][] attributes =
            {
                Encoding.UTF8.GetBytes("first attribute value"),
                Encoding.UTF8.GetBytes("second attribute value"),
                Encoding.UTF8.GetBytes("third attribute value")
            };
            IssuerKeyAndParameters issuer = InvokeSample<IssuerKeyAndParameters>(
                "SetupUProveIssuer", "benchmark software-only issuer", attributes.Length, GroupType.ECC, false);
            IssuerParameters issuerParameters = new IssuerParameters(issuer.IssuerParameters.Serialize());
            issuerParameters.Verify();
            UProveKeyAndToken[] tokens = InvokeSample<UProveKeyAndToken[]>(
                "IssueUProveTokens", issuer, issuerParameters, attributes, 1,
                Encoding.UTF8.GetBytes("token information value"),
                Encoding.UTF8.GetBytes("prover information value"));
            return new PresentationContext
            {
                IssuerParameters = issuerParameters,
                KeyAndToken = tokens[0],
                Attributes = attributes,
                Disclosed = new[] { 2 },
                Scope = Encoding.UTF8.GetBytes("benchmark relying party")
            };
        }

        private static byte[] NewChallenge(string run, int iteration)
        {
            byte[] nonce = new byte[32];
            RandomNumberGenerator.Fill(nonce);
            return Encoding.UTF8.GetBytes(
                "relying-party=benchmark-rp;action=credential-presentation;run=" + run +
                ";iteration=" + iteration.ToString(CultureInfo.InvariantCulture) +
                ";nonce=" + Convert.ToHexString(nonce));
        }

        private static long ToNanoseconds(long ticks)
        {
            return ticks * 1_000_000_000L / Stopwatch.Frequency;
        }

        private static Sample MeasurePresentation(PresentationContext context, string run, int iteration)
        {
            byte[] challenge = NewChallenge(run, iteration);

            // User: prepare the prover parameters, then measure proof generation.
            ProverPresentationProtocolParameters proverParameters =
                new ProverPresentationProtocolParameters(
                    context.IssuerParameters, context.Disclosed, challenge, context.KeyAndToken, context.Attributes)
                {
                    PseudonymAttributeIndex = 1,
                    PseudonymScope = context.Scope
                };

            long userStart = Stopwatch.GetTimestamp();
            PresentationProof proof = PresentationProof.Generate(proverParameters);
            long userDuration = ToNanoseconds(Stopwatch.GetTimestamp() - userStart);

            // RP: prepare the verifier parameters for the same challenge and verify the proof.
            VerifierPresentationProtocolParameters verifierParameters =
                new VerifierPresentationProtocolParameters(
                    context.IssuerParameters, context.Disclosed, challenge, context.KeyAndToken.Token)
                {
                    PseudonymAttributeIndex = 1,
                    PseudonymScope = context.Scope
                };

            long rpStart = Stopwatch.GetTimestamp();
            proof.Verify(verifierParameters);
            long rpDuration = ToNanoseconds(Stopwatch.GetTimestamp() - rpStart);

            return new Sample { UserDuration = userDuration, RpDuration = rpDuration };
        }

        private static void WriteRecord(StreamWriter writer, object record)
        {
            writer.Write(JsonSerializer.Serialize(record));
            writer.Write('\n');
        }

        private static void WriteResults(string outputPath, int iterations, int warmup,
            PresentationContext context, IList<Sample> samples)
        {
            string temporaryPath = outputPath + ".tmp";
            using (FileStream stream = File.Create(temporaryPath))
            using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                WriteRecord(writer, new
                {
                    type = "run",
                    system = SystemName,
                    phase = "SSO",
                    label = "credential presentation",
                    iterations,
                    warmup,
                    clock = "System.Diagnostics.Stopwatch",
                    dotnet = RuntimeInformation.FrameworkDescription,
                    runtime_identifier = RuntimeInformation.RuntimeIdentifier,
                    upstream_revision = UpstreamRevision,
                    fixture = new
                    {
                        group = GroupType.ECC.ToString(),
                        attributes = context.Attributes.Length,
                        disclosed = context.Disclosed,
                        pseudonym_attribute_index = 1,
                        scope_exclusive_pseudonym = true
                    }
                });
                WriteRecord(writer, new
                {
                    type = "role",
                    system = SystemName,
                    phase = "SSO",
                    role = "IdP",
                    status = "n/a",
                    reason = "offline issuer during presentation"
                });
                for (int iteration = 0; iteration < samples.Count; iteration++)
                {
                    WriteRecord(writer, new
                    {
                        type = "sample",
                        system = SystemName,
                        phase = "SSO",
                        iteration,
                        role = "User",
                        duration_ns = samples[iteration].UserDuration
                    });
                }
                for (int iteration = 0; iteration < samples.Count; iteration++)
                {
                    WriteRecord(writer, new
                    {
                        type = "sample",
                        system = SystemName,
                        phase = "SSO",
                        iteration,
                        role = "RP",
                        duration_ns = samples[iteration].RpDuration
                    });
                }
            }
            File.Move(temporaryPath, outputPath, true);
        }

        public static void Main()
        {
            int iterations = ReadCount("ITERATIONS", 100000, 1);
            int warmup = ReadCount("WARMUP", 1000, 0);
            string outputDirectory = Environment.GetEnvironmentVariable("OUTPUT_DIR") ?? "results";
            Directory.CreateDirectory(outputDirectory);
            PresentationContext context = CreatePresentation();

            for (int iteration = 0; iteration < warmup; iteration++)
            {
                MeasurePresentation(context, "warmup-" + Guid.NewGuid().ToString("N"), iteration);
            }

            string run = Guid.NewGuid().ToString("N");
            Sample[] samples = new Sample[iterations];
            for (int iteration = 0; iteration < iterations; iteration++)
            {
                samples[iteration] = MeasurePresentation(context, run, iteration);
            }
            WriteResults(Path.Combine(outputDirectory, "uprove_sso.ndjson"), iterations, warmup, context, samples);
        }
    }
}
