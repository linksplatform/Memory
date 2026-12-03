from conan import ConanFile
from conan.tools.build import check_min_cppstd
from conan.tools.files import copy
import os


class PlatformMemoryConan(ConanFile):
    name = "platform.memory"
    license = "Unlicense"
    homepage = "https://github.com/linksplatform/Memory"
    package_type = "header-library"
    settings = "os", "arch", "compiler", "build_type"
    exports_sources = "*.h", "LICENSE"
    no_copy_source = True

    def requirements(self):
        self.requires("mio/cci.20201220", transitive_headers=True)
        self.requires("ms-gsl/4.0.0", transitive_headers=True)

    def validate(self):
        check_min_cppstd(self, 20)

    def package_id(self):
        self.info.clear()

    def package(self):
        copy(self, "*.h", self.source_folder, os.path.join(self.package_folder, "include"))
        copy(self, "LICENSE", self.source_folder, os.path.join(self.package_folder, "licenses"))

    def package_info(self):
        self.cpp_info.bindirs = []
        self.cpp_info.libdirs = []
        self.cpp_info.set_property("cmake_file_name", "Platform.Memory")
        self.cpp_info.set_property("cmake_target_name", "Platform.Memory::Platform.Memory")
