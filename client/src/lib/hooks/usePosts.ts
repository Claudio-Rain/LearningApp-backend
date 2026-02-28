import {
  keepPreviousData,
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import agent from "../api/agent";
import { useLocation } from "react-router";
import { useAccount } from "./useAccount";
import { useStore } from "./useStore";
import { FieldValues } from "react-hook-form";
import { UpdatePostDto } from "../types/posts";

export const usePosts = (id?: string) => {
  const {
    postStore: { filter, startDate },
  } = useStore();
  const queryClient = useQueryClient();
  const { currentUser } = useAccount();
  const location = useLocation();

  const {
    data: postsGroup,
    isLoading,
    isFetchingNextPage,
    fetchNextPage,
    hasNextPage,
  } = useInfiniteQuery<PagedList<Post, string>>({
    queryKey: ["posts", filter, startDate],
    queryFn: async ({ pageParam = null }) => {
      const response = await agent.get<PagedList<Post, string>>("/posts", {
        params: { cursor: pageParam, pageSize: 8, filter, startDate },
      });
      return response.data;
    },
    placeholderData: keepPreviousData,
    initialPageParam: null,
    getNextPageParam: (lastPage) => lastPage.nextCursor,
    enabled: !id && location.pathname === "/posts" && !!currentUser,
    select: (data) => ({
      ...data,
      pages: data.pages.map((page) => ({
        ...page,
        items: page.items.map((post) => post),
      })),
    }),
  });

  const { data: post, isLoading: isLoadingPost } = useQuery({
    queryKey: ["posts", id],
    queryFn: async () => (await agent.get<Post>(`/posts/${id}`)).data,
    enabled: !!id && !!currentUser,
    select: (data) => ({ ...data, isLikeSent: false }),
  });

  const updatePost = useMutation({
    mutationFn: async ({
      postId,
      updatePostDto,
    }: {
      postId: string;
      updatePostDto: UpdatePostDto;
    }) => {
      const response = await agent.put<void>(`/posts/${postId}`, updatePostDto);
      return response;
    },
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: ["posts"] });
      queryClient.invalidateQueries({ queryKey: ["post", variables.postId] });
    },
  });

  const createPost = useMutation({
    mutationFn: async (values: FieldValues) => {
      const response = await agent.post<string>("/posts", values);
      return response.data;
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["posts"] }),
  });

  const uploadPostPicture = useMutation({
    mutationFn: async ({ postId, file }: { postId: string; file: Blob }) => {
      const formData = new FormData();
      formData.append("file", file);

      const response = await agent.post(`/posts/${postId}/picture`, formData, {
        headers: { "Content-Type": "multipart/form-data" },
      });
      return response;
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["posts"] });
    },
  });

  const deletePost = useMutation({
    mutationFn: async (postId: string) => {
      await agent.delete(`/posts/${postId}`);
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["posts"] }),
  });

  const updatePostPicture = useMutation({
    mutationFn: async ({ postId, file }: { postId: string; file: Blob }) => {
      const formData = new FormData();
      formData.append("file", file);

      const response = await agent.put(`/posts/${postId}/picture`, formData, {
        headers: { "Content-Type": "multipart/form-data" },
      });
      return response;
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["posts"] });
    },
  });

  const updateLike = useMutation({
    mutationFn: async (postId: string) => {
      await agent.post(`/posts/${postId}/like`);
    },
    onSuccess: (_data, postId) =>
      queryClient.invalidateQueries({ queryKey: ["posts", postId] }),
  });

  return {
    postsGroup,
    isFetchingNextPage,
    fetchNextPage,
    hasNextPage,
    isLoading,

    updatePost,
    createPost,
    deletePost,
    uploadPostPicture,
    updatePostPicture,

    post,
    isLoadingPost,
    updateLike,
  };
};
