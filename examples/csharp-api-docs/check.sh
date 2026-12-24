#!/usr/bin/env bash
set -euo pipefail

site_dir=${1:?Pass the path to the generated DocFX site}
for type in IArrayMemory ArrayMemory DirectMemoryAsArrayMemoryAdapter FileArrayMemory FunctionArrayMemory VirtualArrayMemory; do
    member=$(awk -v anchor="id=\"Platform_Memory_${type}_1_Item_System_Int64_\"" '
        index($0, anchor) { in_indexer = 1; next }
        in_indexer && /<h[1-4] / { exit }
        in_indexer { print }
    ' "$site_dir/api/Platform.Memory.$type-1.html")

    for text in \
        'Gets or sets the element at the specified index.' \
        'Возвращает или устанавливает элемент по указанному индексу.' \
        'The index of the element to get or set.' \
        'Индекс элемента, который нужно получить или установить.'; do
        if [[ $member != *"$text"* ]]; then
            echo "$type indexer documentation is missing '$text'" >&2
            exit 1
        fi
    done
done

grep -Fq 'The zero-based index of the initialized element.' \
    "$site_dir/api/Platform.Memory.DistributedDirectMemory-1.html" || {
    echo 'DistributedDirectMemory index description is missing' >&2
    exit 1
}
