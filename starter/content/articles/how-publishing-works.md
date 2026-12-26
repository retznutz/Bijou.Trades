---
title: How publishing works
description: What happens between pressing Save and a visitor seeing the change.
type: article
date: 2026-12-20
author: The site team
tags:
  - publishing
keyPoints: |
  - Pages are built when you save, not when someone visits.
  - The HTML and Markdown versions come from the same file.
  - A page that can't be read keeps its last published version.
next: articles/describing-images
---

Saving a page writes its Markdown file first. The server then builds an HTML file and a Markdown file from it, compresses both, and starts serving them.

## Why visitors never wait

By the time someone opens the page, the work is done. The server only picks which finished file to send:

- Browsers and search engines get HTML.
- Assistants that ask for Markdown get Markdown.

## What about lists and menus?

They are rebuilt straight after the page itself, so a new article appears in the [article list](/articles) a moment later.
