"""Reproduce the lockfile audit scope with Conan 2.36.0 and no network."""

from conan.api.conan_api import ConanAPI
from conan.cli.cli import Cli

api = ConanAPI()
cli = Cli(api)
cli.add_commands()
api.audit.list = lambda refs, provider: {"references": refs}
cli.run(["audit", "list", "--lockfile", "cpp/conan.lock", "--format=json"])
