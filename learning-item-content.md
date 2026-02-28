# LearningItem Content Schema

## Current Version
SchemaVersion: 1

# Type: **Flashcard**

```json
{
  "schemaVersion": 1,
  "type": "flashcard",
  "front": {
    "blocks": []
  },
  "back": {
    "blocks": []
  }
}
```

---

# RichDocument

```json
{
  "blocks": [
    {
      "type": "paragraph",
      "children": [
        { "text": "Normal text" },
        { "text": "Bold text", "bold": true }
      ]
    }
  ]
}
```

---

# Allowed Blocks (v1)

- paragraph
- code
- image

---

## paragraph

```json
{
  "type": "paragraph",
  "children": [
    { "text": "Text", "bold": true, "italic": false }
  ]
}
```

### Allowed styles:
- bold (boolean)
- italic (boolean)
- underline (boolean)
- code (boolean)

---

## code example

```json
{
  "type": "code",
  "language": "csharp",
  "content": "public void Execute() {}"
}
```

---

## image

```json
{
  "type": "image",
  "url": "https://cdn.myapp.com/image.png",
  "alt": "Optional description"
}
```

---

# Rules v1

- schemaVersion must always be 1
- type must always be "flashcard"
- front and back must contain a RichDocument
- Only the blocks defined above are allowed

---

# Notes

- Raw HTML is not allowed.
- CSS styles are not allowed.
- The model is semantic and multiplatform.
- Any structural changes require incrementing the schemaVersion.