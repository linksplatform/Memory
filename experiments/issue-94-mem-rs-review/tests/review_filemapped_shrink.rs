use platform_mem::{FileMapped, RawMem};

fn setup(name: &str) -> (tempfile::TempDir, std::path::PathBuf) {
    let dir = tempfile::tempdir().unwrap();
    let path = dir.path().join(name);
    {
        let mut mem = FileMapped::<u64>::open(&path).unwrap();
        mem.grow_filled(3, 42).unwrap();
    }
    (dir, path)
}

#[test]
fn shrink_zero_on_reopened_file_wipes_it() {
    let (_d, path) = setup("a.bin");
    println!("file len before = {}", std::fs::metadata(&path).unwrap().len());
    {
        let mut mem = FileMapped::<u64>::from_path(&path).unwrap(); // len() == 0, nothing adopted yet
        mem.shrink(0).unwrap(); // removing zero elements: should be a no-op
    }
    let after = std::fs::metadata(&path).unwrap().len();
    println!("file len after shrink(0) = {after}");
    let mem = FileMapped::<u64>::open(&path).unwrap();
    println!("open() adopted = {:?}", &mem[..]);
    assert!(after >= FileMapped::<u64>::MIN_FILE_SIZE, "file shorter than MIN_FILE_SIZE: {after}");
    assert_eq!(&mem[..3], &[42, 42, 42]);
}

#[test]
fn clear_on_reopened_empty_view_wipes_file() {
    let (_d, path) = setup("b.bin");
    {
        let mut mem = FileMapped::<u64>::from_path(&path).unwrap();
        mem.clear().unwrap(); // len() == 0
    }
    let after = std::fs::metadata(&path).unwrap().len();
    println!("file len after clear() = {after}");
    assert!(after >= FileMapped::<u64>::MIN_FILE_SIZE);
}
