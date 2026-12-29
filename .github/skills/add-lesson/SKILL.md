---
name: add-lesson
description: Add or substantially rewrite a course lesson (README, Python notebook and .NET app). Use when asked for a new lesson or a new topic in this course.
---

# Add a lesson

1. Read `CONTRIBUTING.md` and `lessons/04-tools/`, which is the reference lesson.
2. Create `lessons/NN-short-name/` with `README.md`, `notebook.ipynb` and `app.cs`.
3. Reuse the operations desk scenario and the shared helpers.
4. Run `python scripts/run_notebooks.py NN-short-name` and `dotnet run app.cs` from the lesson folder.
5. Update the lesson table in the root `README.md` and the previous and next links.
6. Run `python scripts/check_repo.py` and report what actually passed.
