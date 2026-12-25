"""Puts the files of the pictures for the website into a folder, to use the app with them: python scripts/use/files.py <folder>"""
import importlib.util, os, pathlib, shutil, sys

to = pathlib.Path(sys.argv[1]).resolve()
to.mkdir(parents=True, exist_ok=True)
os.environ["ODDPDFS_PICTURES_WORK"] = str(to / "made")
spec = importlib.util.spec_from_file_location("pictures", pathlib.Path(__file__).parent.parent / "make-pictures.py")
pictures = importlib.util.module_from_spec(spec)
spec.loader.exec_module(pictures)
pictures.make_files()
for file in pictures.FILES.iterdir():
    shutil.copy(file, to / file.name)
print(len(list(to.glob("*.pdf"))), "files")
