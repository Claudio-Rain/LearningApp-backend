import { z } from "zod";
import { requiredString } from "../util/util";
import DOMPurify from "dompurify";

export const postSchema = z.object({
  title: requiredString("Title"),
  content: z
    .string({ required_error: "Content is required" })
    .min(1, { message: "Content is required" })
    .transform((html) =>
      DOMPurify.sanitize(html, {
        USE_PROFILES: { html: true },
      })
    ),
  category: requiredString("Category"),
});

export type PostSchema = z.infer<typeof postSchema>;
