#set document(title: "Platform.Memory C# source")
#set page(numbering: "1")
#set text(size: 9pt)
#show raw.where(block: true): set text(size: 8pt)

= Platform.Memory C\# source

#let files = read("obj/pdf-sources.txt").trim().split("\n")
#assert(files.len() > 0 and files.first() != "", message: "No C# library sources")
#for file in files {
  heading(level: 2, file.split("/").last())
  raw(read(file), lang: "cs", block: true)
}
