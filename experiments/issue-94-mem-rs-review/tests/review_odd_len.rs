use platform_mem::{FileMapped, RawMem};
// A file written by C# FileMappedResizableDirectMemory is truncated to UsedCapacity bytes on Dispose,
// which need not be a multiple of size_of::<T>() nor of the page size.
#[test]
fn open_csharp_style_truncated_file() {
    let dir = tempfile::tempdir().unwrap();
    let path = dir.path().join("cs.bin");
    let mut bytes = Vec::new();
    for v in [1u64, 2, 3] { bytes.extend_from_slice(&v.to_le_bytes()); }
    bytes.extend_from_slice(&[9, 9]); // 26 bytes: 3 u64 + 2 stray bytes
    std::fs::write(&path, &bytes).unwrap();
    let r = FileMapped::<u64>::open(&path);
    match r {
        Ok(mut m) => {
            println!("adopted = {:?}, stored_len = {}", &m[..], m.stored_len());
            m.grow_filled(1, 4).unwrap();
            println!("after grow = {:?}", &m[..]);
        }
        Err(e) => println!("open error = {e}"),
    }
    drop(dir);
}
