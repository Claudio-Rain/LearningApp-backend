export interface Category {
  value: string
  label: string
}

export const categories: Category[] = [
  { value: "dotnet",      label: ".NET" },
  { value: "javascript",  label: "Javascript" },
  { value: "ai",          label: "AI" },
  { value: "devops",      label: "DevOps" },
  { value: "react",       label: "React" },
]

export const getCategoryLabel = (key: string): string =>
  categories.find(c => c.value === key)?.label ?? key
