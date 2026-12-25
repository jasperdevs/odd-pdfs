# The Rust engine

The work with pictures: opening and shrinking photos, and packing pages. `src/OddPdfs.Engine/Editing/PictureWork.cs` calls it.

| | |
|---|---|
| `engine/` | Ours |
| `border/`, `csharp/`, `deny.toml` | The same in every Odd app, copied from [odd-suite](https://github.com/jasperdevs/odd-suite/tree/main/core). Its README explains how to write a function. Changes are made there and copied here |

```
cargo test && cargo clippy --all-targets -- -D warnings && cargo fmt --check
```

`dotnet build` builds it with the app. To take a finished library instead, use `-p:OddEngineFolder=<folder>`.
