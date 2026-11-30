"""Pack the .NET client and run its fixture quickstart from a clean consumer."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
SAMPLE = ROOT / "samples" / "console"
VERSION = "0.0.0-local"
PROJECTS = ["CoinGlimpse.Interfaces", "CoinGlimpse.DataObjects", "CoinGlimpse.External.Crypto"]
EXPECTED = ["Synthetic fixture", "bitcoin USD 42.50 (stale)", "ethereum USD 12.75 (stale)"]


def verify(work):
    feed = work / "feed"
    feed.mkdir()
    for project in PROJECTS:
        subprocess.run(
            ["dotnet", "pack", ROOT / project / f"{project}.csproj", "-c", "Release",
             "-o", feed, f"-p:Version={VERSION}"], check=True,
        )

    # Copy source files only. The consumer has its own project, restore and build outputs.
    consumer = work / "consumer"
    consumer.mkdir()
    for source in SAMPLE.glob("*.cs"):
        shutil.copy(source, consumer)
    project = ET.parse(SAMPLE / "ConsoleQuickstart.csproj")
    references = project.findall(".//ProjectReference")
    if len(references) != 1:
        raise ValueError("Expected a single client project reference in the console sample.")
    reference = references[0]
    reference.tag = "PackageReference"
    reference.attrib = {"Include": PROJECTS[-1], "Version": VERSION}
    project.write(consumer / "Consumer.csproj", encoding="utf-8")

    # Resolve every CoinGlimpse package from this run, including transitive dependencies.
    config = consumer / "NuGet.Config"
    config.write_text("""<configuration>
  <packageSources>
    <clear />
    <add key="local" value="../feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="CoinGlimpse.*" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
""", encoding="utf-8")
    env = {**os.environ, "NUGET_PACKAGES": str(work / "packages")}
    subprocess.run(["dotnet", "restore", "--configfile", config], cwd=consumer, env=env, check=True)
    subprocess.run(["dotnet", "build", "--no-restore"], cwd=consumer, env=env, check=True)
    for args in [[], ["--di"]]:
        run = subprocess.run(["dotnet", "run", "--no-build", "--", *args], cwd=consumer,
                             env=env, check=True, stdout=subprocess.PIPE, text=True)
        if run.stdout.splitlines() != EXPECTED:
            raise ValueError(f"Unexpected fixture output for arguments {args}: {run.stdout!r}")
    print("Local package install passed for plain C# and dependency injection.")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="coinglimpse-install-") as directory:
        verify(Path(directory))
