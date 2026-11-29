use platform_mem::{FileMapped, RawMem};

// Safe code only: a non-POD element type adopted from stale file bytes.
#[test]
fn bool_from_stale_file_bytes() -> Result<(), Box<dyn std::error::Error>> {
    let dir = tempfile::tempdir()?;
    let path = dir.path().join("b.bin");
    std::fs::write(&path, [2u8; 16])?;
    let mut mem = FileMapped::<bool>::from_path(&path)?;
    mem.grow_filled(1, false)?;
    let raw: u8 = unsafe { std::mem::transmute(mem[0]) };
    println!("bool byte = {raw}");
    assert_eq!(raw, 0, "grow_filled(1, false) produced a bool with byte {raw}");
    Ok(())
}

#[test]
fn zeroable_bool_from_stale_file_bytes() -> Result<(), Box<dyn std::error::Error>> {
    // grow_zeroable is safe and only requires Zeroable (bool is Zeroable, not AnyBitPattern)
    let dir = tempfile::tempdir()?;
    let path = dir.path().join("b.bin");
    std::fs::write(&path, [7u8; 16])?;
    let mut mem = FileMapped::<bool>::from_path(&path)?;
    let v = mem.grow_zeroable(1)?;
    let raw: u8 = unsafe { std::mem::transmute(v[0]) };
    println!("bool byte = {raw}");
    assert_eq!(raw, 0);
    Ok(())
}

#[test]
fn string_from_previous_run_is_dangling() -> Result<(), Box<dyn std::error::Error>> {
    let dir = tempfile::tempdir()?;
    let path = dir.path().join("s.bin");
    {
        let mut mem = FileMapped::<String>::from_path(&path)?;
        mem.grow_with(1, || "hello world, heap string".to_string())?;
    } // the String is dropped (heap freed), but its ptr/len/cap stay in the file
    let mut mem = FileMapped::<String>::from_path(&path)?;
    let mut calls = 0;
    mem.grow_with(1, || { calls += 1; String::from("fresh") })?;
    println!("initializer calls = {calls}, stored_len = {}", mem.stored_len());
    // No unsafe above: element 0 is now a String pointing to freed heap memory.
    // Don't touch or drop it; forget the memory to avoid a double free in the test runner.
    assert_eq!(calls, 1, "grow_with skipped the initializer and adopted a dangling String");
    Ok(())
}
