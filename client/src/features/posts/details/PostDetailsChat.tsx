import {
  Box,
  Typography,
  TextField,
  Avatar,
  CircularProgress,
  Grid2,
} from "@mui/material";
import { Link, useParams } from "react-router";
import { useComments } from "../../../lib/hooks/useComments";
import { timeAgo } from "../../../lib/util/util";
import { FieldValues, useForm } from "react-hook-form";
import { observer } from "mobx-react-lite";

const PostDetailsChat = observer(function PostDetailsChat() {
  const { id } = useParams();
  const { commentStore } = useComments(id);
  const {
    register,
    handleSubmit,
    formState: { isSubmitting },
  } = useForm();

  const addComment = async (data: FieldValues) => {
    try {
      await commentStore.hubConnection?.invoke("SendComment", {
        postId: id,
        body: data.body,
      });
    } catch (error) {
      console.log(error);
    }
  };

  const handleKeyPress = (event: React.KeyboardEvent<HTMLDivElement>) => {
    if (event.key === "Enter" && !event.shiftKey) {
      event.preventDefault();
      handleSubmit(addComment)();
    }
  };

  return (
    <>
      <Box sx={{}}>
        <Typography variant="h6">Chat about this event</Typography>
      </Box>
      <Grid2>
        <div>
          <form>
            <TextField
              {...register("body", { required: true })}
              variant="outlined"
              fullWidth
              multiline
              rows={2}
              placeholder="Enter your comment (Enter to submit, SHIFT + Enter for new line)"
              onKeyDown={handleKeyPress}
              slotProps={{
                input: {
                  endAdornment: isSubmitting ? (
                    <CircularProgress size={24} />
                  ) : null,
                },
              }}
            />
          </form>
        </div>

        <Box sx={{ overflow: "auto" }}>
          {commentStore.comments.map((comment: ChatComment) => (
            <Box
              key={comment.id}
              sx={{ display: "flex", my: 2, alignItems: "flex-start" }}
            >
              <Avatar src={comment.imageUrl} alt="user image" sx={{ mr: 1 }} />
              {/* Contenedor principal del texto */}
              <Box
                display="flex"
                flexDirection="column"
                sx={{
                  minWidth: 0,
                  maxWidth: 1000, // por ejemplo 600px, ajústalo a tu diseño
                }}
              >
                <Box display="flex" alignItems="center" gap={3}>
                  <Typography
                    component={Link}
                    to={`/profiles/${comment.userId}`}
                    variant="subtitle1"
                    sx={{ fontWeight: "bold", textDecoration: "none" }}
                  >
                    {comment.displayName}
                  </Typography>
                  <Typography variant="body2" color="textSecondary">
                    {timeAgo(comment.createdAt)}
                  </Typography>
                </Box>

                {/* El propio texto del comentario */}
                <Typography
                  variant="body1"
                  sx={{
                    // conserva saltos de línea pero permite wrap
                    whiteSpace: "pre-wrap",
                    // inserta quiebres de palabra cuando sea necesario
                    wordBreak: "break-word",
                    overflowWrap: "break-word",
                  }}
                >
                  {comment.body}
                </Typography>
              </Box>
            </Box>
          ))}
        </Box>
      </Grid2>
    </>
  );
});

export default PostDetailsChat;
