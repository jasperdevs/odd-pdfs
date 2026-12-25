# OddPDFs

Read, sign, organize, shrink and black out PDFs on your own computer. Free and open source, for Windows, Mac and Linux. From the maker of [OddSnap](https://github.com/jasperdevs/odd-snap).

**It is not out yet.** The code is being written here. There is nothing to download so far.

## Build it

```
git clone --recurse-submodules --shallow-submodules https://github.com/jasperdevs/odd-pdfs
cd odd-pdfs
dotnet test src/OddPdfs.Engine.Tests/OddPdfs.Engine.Tests.csproj
dotnet run --project src/OddPdfs                 # Windows
dotnet run --project src/OddPdfs.Desktop         # Linux and macOS
```

## License

[GPL-3.0](LICENSE)
