use platform_mem::FileArray;
use std::collections::HashSet;

#[test]
fn concurrent_push_loses_elements() {
    let array = FileArray::<u64>::temp().unwrap();
    const THREADS: u64 = 4;
    const PER: u64 = 500;
    let indices: Vec<usize> = std::thread::scope(|s| {
        let hs: Vec<_> = (0..THREADS)
            .map(|t| {
                let array = &array;
                s.spawn(move || (0..PER).map(|i| array.push(t * PER + i + 1).unwrap()).collect::<Vec<_>>())
            })
            .collect();
        hs.into_iter().flat_map(|h| h.join().unwrap()).collect()
    });
    let unique: HashSet<_> = indices.iter().copied().collect();
    let len = array.len().unwrap();
    println!("pushes = {}, unique indices returned = {}, len = {len}", indices.len(), unique.len());
    assert_eq!(len as u64, THREADS * PER);
    assert_eq!(unique.len(), indices.len());
}
