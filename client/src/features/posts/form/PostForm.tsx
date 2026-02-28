// src/features/posts/PostForm.tsx
import { Box, Button, Typography } from "@mui/material";
import { usePosts } from "../../../lib/hooks/usePosts";
import { useNavigate, useParams } from "react-router";
import { useForm } from "react-hook-form";
import { useEffect, useState } from "react";
import { postSchema, PostSchema } from "../../../lib/schemas/postSchema";
import { zodResolver } from "@hookform/resolvers/zod";
import TextInput from "../../../app/shared/components/TextInput";
import SelectInput from "../../../app/shared/components/SelectInput";
import FormPostContent from "./postContentEditor";
import PostImageUploadPreview from "./PostImageUpload";
import DOMPurify from "dompurify";
import { categories } from "../../../lib/constants/categories";
import { UpdatePostDto } from "../../../lib/types/posts";

export default function PostForm() {
  const {
    control,
    reset,
    handleSubmit,
    watch,
    setValue
  } = useForm<PostSchema>({
    mode: "onTouched",
    resolver: zodResolver(postSchema),
  });

  const navigate = useNavigate();
  const { id } = useParams();
  const {
    updatePost,
    createPost,
    uploadPostPicture,
    updatePostPicture,
    post,
    isLoadingPost,
  } = usePosts(id);

  const [selectedFile, setSelectedFile] = useState<File | null>(null);

  useEffect(() => {
    if (post) {
      reset({ ...post });
    }
    setSelectedFile(null);
  }, [post, post?.postImageUrl, reset]);

  const onSubmit = async (data: PostSchema) => {
    const { content, ...rest } = data;
    const cleanContent = DOMPurify.sanitize(content, {
      USE_PROFILES: { html: true },
    });

    const flattenedData = {
      ...rest,
      content: cleanContent,
    };

    try {
      if (post) {
        const updatePostDto: UpdatePostDto = {
          title: data.title,
          content: cleanContent,
          category: data.category,
        };
        console.log(updatePostDto, post.id);
        await updatePost.mutateAsync({ postId: post.id, updatePostDto });

        if (selectedFile) {
          if (post.postImageUrl) {
            await updatePostPicture.mutateAsync({
              postId: post.id,
              file: selectedFile,
            });
          } else {
            await uploadPostPicture.mutateAsync({
              postId: post.id,
              file: selectedFile,
            });
          }
        }

        navigate(`/posts/${post.id}`);
      } else {
        const createdPostId = await createPost.mutateAsync(flattenedData);

        if (selectedFile) {
          await uploadPostPicture.mutateAsync({
            postId: createdPostId,
            file: selectedFile,
          });
        }

        navigate(`/posts/${createdPostId}`);
      }
    } catch (error) {
      console.error(error);
    }
  };

  if (isLoadingPost) return <Typography>Loading post...</Typography>;

  return (
    <Box
      component="form"
      onSubmit={handleSubmit(onSubmit)}
      display="flex"
      flexDirection="column"
      gap={3}
    >
      <TextInput label="Title" control={control} name="title" />
      <SelectInput
        items={categories.map((c) => ({ text: c.label, value: c.value }))}
        label="Category"
        control={control}
        name="category"
      />
      <PostImageUploadPreview
        onFileSelect={setSelectedFile}
        initialUrl={post?.postImageUrl ?? null}
      />
      <FormPostContent
        value={watch("content")}
        onChange={(val) => setValue("content", val, { shouldValidate: true })}
      />
      <Box display="flex" justifyContent="end" gap={3}>
        <Button onClick={() => navigate(-1)} color="inherit">
          Cancel
        </Button>
        <Button
          type="submit"
          color="success"
          variant="contained"
          disabled={
            updatePost.isPending ||
            createPost.isPending
          }
        >
          Submit
        </Button>
      </Box>
    </Box>
  );
}
