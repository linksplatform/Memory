#!/bin/bash

git clone https://github.com/linksplatform/conan-center-index
cd conan-center-index && cd recipes
conan create platform.interfaces/all --version 0.3.41 --build=missing
conan create platform.delegates/all --version 0.3.7 --build=missing
conan create platform.exceptions/all --version 0.3.2 --build=missing
conan create platform.converters/all --version 0.2.0 --build=missing
conan create platform.hashing/all --version 0.5.4 --build=missing
conan create platform.ranges/all --version 0.2.0 --build=missing
conan create platform.random/all --version 0.2.0 --build=missing
conan create platform.equality/all --version 0.0.1 --build=missing
conan create platform.collections/all --version 0.2.1 --build=missing
