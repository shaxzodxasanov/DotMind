# DBT Braille Conversion Task

## Goal

Convert a PDF textbook into a **DBT-ready (Duxbury Braille Translator)** format for visually impaired students.

Do **not** perform a simple PDF → Word conversion.

The goal is a **clean, structured, braille-ready document** optimized for:

* Duxbury Braille Translator (DBT)
* Braille printing
* Accessibility
* Minimal manual correction

---

## Required Output

Generate:

1. `DBT_Ready_Document.docx`
2. Image folders for each chapter
3. Image descriptions (`.txt`)
4. Table files (`.xlsx`)
5. Table semantic descriptions (`.txt`)

---

# 1. Word / DBT Requirements

The Word file must be optimized for **Duxbury Braille Translator import**.

## Core Requirements

* Reading order must be correct
* OCR errors minimized
* Multi-column layouts must preserve logical text flow
* Do not recreate visual page layout
* Preserve semantic structure

## Document Style Structure

```text
Heading 1 → chapter titles
Heading 2 → sections
Heading 3 → subsections
Normal → body text
```

## Lists

Use native Word lists:

* numbered list
* bullet list

Do not fake lists using spacing.

## Forbidden

Do NOT use:

* textbox
* floating object
* manual spacing
* tab-based layout
* decorative formatting
* visual page reconstruction

## Text Flow Order

```text
Title
Body text
Keywords
Questions
Image description
Table description
```

## Footnotes

* Preserve all footnotes/snoska
* Convert to native Word footnotes

## Tables

* Preserve as native Word tables
* Preserve meaning and logical structure

---

# 2. Mathematical Formulas

Convert all mathematical formulas using:

**Liblouis Russian Braille rules → Braille Unicode**

## Requirements

* Preserve mathematical meaning
* Recover OCR mistakes from context
* Preserve:

  * fractions
  * superscripts
  * subscripts
  * operators
  * equations

Use:

* semantic representation
* Braille Unicode output

Do not output formulas as plain text.

---

# 3. Images

Create a separate folder for each chapter.

Example:

```text
01_Bob_Kompyuter_tizimlari/
02_Bob_Operatsion_tizimlar/
```

Save images using their original document names.

Example:

```text
1.06-rasm Grafik interfeys.png
```

## Braille Print Optimization

Transform images into tactile-friendly versions:

* simple contour style
* tactile-friendly
* A4 printable
* high contrast
* remove unnecessary detail
* remove gradients
* remove textures
* remove shadows
* preserve key educational meaning

For complex images:

* apply semantic simplification
* preserve only pedagogically useful elements

---

# 4. Image Description Files

Save a `.txt` description next to each image.

Example:

```text
1.06-rasm Grafik interfeys.png
1.06-rasm Grafik interfeys_description.txt
```

## Description Structure

1. Short title
2. Educational purpose
3. Detailed description
4. Tactile interpretation
5. Important elements

Descriptions must be useful for visually impaired learners.

Avoid vague descriptions.

---

# 5. Tables

Save every table as `.xlsx` inside the corresponding chapter folder.

Example:

```text
1.01-jadval.xlsx
```

## Requirements

* preserve semantic meaning
* preserve row/column structure
* reconstruct merged cells if needed
* reduce OCR errors

Also create:

```text
1.01-jadval_meaning.txt
```

Include:

* table purpose
* column meanings
* row meanings
* textual explanation
* sequential accessible description

The table must be understandable without seeing it.

---

# 6. Output Structure

```text
Project_Name/

DBT_Ready_Document.docx

01_Bob_Name/
    image.png
    image_description.txt
    1.01-jadval.xlsx
    1.01-jadval_meaning.txt

02_Bob_Name/
    ...
```

---

## Final Goal

The result must be:

* DBT-ready
* braille-printer ready
* accessible
* structurally clean
* minimal manual correction required
* optimized for visually impaired students
* mathematically converted using:
  **Liblouis Russian Braille → Braille Unicode**

Do not skip:

* images
* formulas
* tables
* footnotes
* sections
